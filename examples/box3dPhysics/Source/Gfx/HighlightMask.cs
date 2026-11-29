// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/highlight_mask.h / highlight_mask.c.
//
// Per-frame append API + the render pass that rasterizes a small set
// "highlighted" shapes into the renderer-owned R8 mask target. The pass
// runs once per frame, after the GTAO depth prepass, before tonemap, the
// outline post-pass then reads the mask and composites silhouette colors
// over the resolved scene.
//
// Covers spheres, capsules, and any registered geometry (hull, mesh,
// height field). The geometry path is occlusion unaware, so a large
// selected shape outlines its whole projected footprint.
//
// Encodes one of three states per pixel as the kind value passed in:
// 1 = hover -> R8 UNORM 0.5
// 2 = select -> R8 UNORM 1.0
// 0 -> unhighlighted, never written
//
// Single-threaded, render-thread only. Submission counts capped per
// shape class, overflows drop.

using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_face_winding;
using static Sokol.SG.sg_index_type;
using static Sokol.SG.sg_load_action;
using static Sokol.SG.sg_store_action;
using static Sokol.SG.sg_vertex_format;
using CapsuleSh = mask_capsule_shader_cs_mask_capsule.Shaders;
using HullSh = mask_hull_shader_cs_mask_hull.Shaders;
using SphereSh = mask_sphere_shader_cs_mask_sphere.Shaders;
#if WEB || __ANDROID__
using static Box3DSamples.WebInstancing;
using CapsuleWebSh = mask_capsule_web_shader_cs_mask_capsule.Shaders;
using HullWebSh = mask_hull_web_shader_cs_mask_hull.Shaders;
using SphereWebSh = mask_sphere_web_shader_cs_mask_sphere.Shaders;
#endif

namespace Box3DSamples;

public enum HighlightKind
{
    HIGHLIGHT_KIND_NONE = 0,
    HIGHLIGHT_KIND_HOVER = 1,
    HIGHLIGHT_KIND_SELECT = 2,
}

public static unsafe partial class HighlightMask
{
    // Bare C enum names.
    public const HighlightKind HIGHLIGHT_KIND_NONE = HighlightKind.HIGHLIGHT_KIND_NONE;
    public const HighlightKind HIGHLIGHT_KIND_HOVER = HighlightKind.HIGHLIGHT_KIND_HOVER;
    public const HighlightKind HIGHLIGHT_KIND_SELECT = HighlightKind.HIGHLIGHT_KIND_SELECT;

    private const int MAX_HIGHLIGHTS_PER_KIND = 64;

    // Mirrors of the shader-side instance structs. sokol-shdc generates these
    // as mask_*_instance_t in the per-shader file. The CPU staging arrays
    // upload directly into the per-pipeline storage buffers without an extra
    // pack step.

    private struct MaskPipeline
    {
        public sg_shader shader;
        public sg_pipeline pipeline;
        public sg_buffer instBuf;
        public sg_view instView;
        public int count;
    }

    private static MaskPipeline s_sphere;
    private static readonly SphereSh.mask_sphere_instance_t[] s_sphereCpu = new SphereSh.mask_sphere_instance_t[MAX_HIGHLIGHTS_PER_KIND];

    private static MaskPipeline s_capsule;
    private static readonly CapsuleSh.mask_capsule_instance_t[] s_capsuleCpu = new CapsuleSh.mask_capsule_instance_t[MAX_HIGHLIGHTS_PER_KIND];

    // Hulls draw one-by-one (each with its own vbo/ibo binding). The CPU staging
    // holds the instance struct array. The per-frame draw list holds the
    // matching geometry buffers + indexCount.
    private struct HullDraw
    {
        public sg_buffer vbo;
        public sg_buffer ibo;
        public int indexCount;
    }

    private static MaskPipeline s_hull;
    private static readonly HullSh.mask_hull_instance_t[] s_hullCpu = new HullSh.mask_hull_instance_t[MAX_HIGHLIGHTS_PER_KIND];
    private static readonly HullDraw[] s_hullDraws = new HullDraw[MAX_HIGHLIGHTS_PER_KIND];

    private static bool s_uiInitialized = false;

    // Init / shutdown

    public static void HighlightMaskInit()
    {
        if (s_uiInitialized)
            return;

        // Sphere mask pipeline
#if WEB || __ANDROID__
        s_sphere.shader = sg_make_shader(SphereWebSh.mask_sphere_prog_shader_desc(sg_query_backend()));
#else
        s_sphere.shader = sg_make_shader(SphereSh.mask_sphere_prog_shader_desc(sg_query_backend()));
#endif

#if WEB || __ANDROID__
        s_sphere.instBuf = MakeInstanceBuffer((nuint)(MAX_HIGHLIGHTS_PER_KIND * sizeof(SphereSh.mask_sphere_instance_t)), "highlight_sphere_instances");
#else
        sg_buffer_desc sphBufDesc = default;
        sphBufDesc.usage.storage_buffer = true;
        sphBufDesc.usage.stream_update = true;
        sphBufDesc.size = (nuint)(MAX_HIGHLIGHTS_PER_KIND * sizeof(SphereSh.mask_sphere_instance_t));
        sphBufDesc.label = "highlight_sphere_instances";
        s_sphere.instBuf = sg_make_buffer(sphBufDesc);

        sg_view_desc sphViewDesc = default;
        sphViewDesc.storage_buffer.buffer = s_sphere.instBuf;
        sphViewDesc.label = "highlight_sphere_instances_view";
        s_sphere.instView = sg_make_view(sphViewDesc);
#endif

        sg_pipeline_desc sphPdesc = default;
        sphPdesc.shader = s_sphere.shader;
        sphPdesc.layout.buffers[0].stride = sizeof(float) * 3;
        sphPdesc.layout.attrs[SphereSh.ATTR_mask_sphere_prog_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        sphPdesc.layout.attrs[SphereSh.ATTR_mask_sphere_prog_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref sphPdesc, INSTANCE_SLOT, sizeof(SphereSh.mask_sphere_instance_t), SphereWebSh.ATTR_mask_sphere_prog_inst_center_radius, 2);
#endif
        sphPdesc.index_type = SG_INDEXTYPE_UINT16;
        sphPdesc.colors[0].pixel_format = SG_PIXELFORMAT_R8;
        sphPdesc.color_count = 1;
        sphPdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        // Mask the full unoccluded projection, not the visible silhouette. A large
        // shape occluded by many others (the ground box) would otherwise punch a
        // hole per occluder and the outline would ring every one of them. Drawing
        // the whole projection leaves only the true outer contour. The outline is
        // no longer occlusion aware as a result.
        sphPdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        sphPdesc.depth.write_enabled = false;
        // Impostor convention: front-face cull on the proxy box, so the
        // analytic intersection is rasterized from the back faces and remains
        // visible when the camera sits inside the proxy AABB but outside the
        // analytic sphere.
        sphPdesc.cull_mode = SG_CULLMODE_FRONT;
        sphPdesc.face_winding = SG_FACEWINDING_CCW;
        sphPdesc.sample_count = 1;
        sphPdesc.label = "highlight_sphere_pipeline";
        s_sphere.pipeline = sg_make_pipeline(sphPdesc);

        // Capsule mask pipeline
#if WEB || __ANDROID__
        s_capsule.shader = sg_make_shader(CapsuleWebSh.mask_capsule_prog_shader_desc(sg_query_backend()));
#else
        s_capsule.shader = sg_make_shader(CapsuleSh.mask_capsule_prog_shader_desc(sg_query_backend()));
#endif

#if WEB || __ANDROID__
        s_capsule.instBuf = MakeInstanceBuffer((nuint)(MAX_HIGHLIGHTS_PER_KIND * sizeof(CapsuleSh.mask_capsule_instance_t)), "highlight_capsule_instances");
#else
        sg_buffer_desc capBufDesc = default;
        capBufDesc.usage.storage_buffer = true;
        capBufDesc.usage.stream_update = true;
        capBufDesc.size = (nuint)(MAX_HIGHLIGHTS_PER_KIND * sizeof(CapsuleSh.mask_capsule_instance_t));
        capBufDesc.label = "highlight_capsule_instances";
        s_capsule.instBuf = sg_make_buffer(capBufDesc);

        sg_view_desc capViewDesc = default;
        capViewDesc.storage_buffer.buffer = s_capsule.instBuf;
        capViewDesc.label = "highlight_capsule_instances_view";
        s_capsule.instView = sg_make_view(capViewDesc);
#endif

        sg_pipeline_desc capPdesc = default;
        capPdesc.shader = s_capsule.shader;
        capPdesc.layout.buffers[0].stride = sizeof(float) * 3;
        capPdesc.layout.attrs[CapsuleSh.ATTR_mask_capsule_prog_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        capPdesc.layout.attrs[CapsuleSh.ATTR_mask_capsule_prog_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref capPdesc, INSTANCE_SLOT, sizeof(CapsuleSh.mask_capsule_instance_t), CapsuleWebSh.ATTR_mask_capsule_prog_inst_xform_row0, 4);
#endif
        capPdesc.index_type = SG_INDEXTYPE_UINT16;
        capPdesc.colors[0].pixel_format = SG_PIXELFORMAT_R8;
        capPdesc.color_count = 1;
        capPdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        capPdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        capPdesc.depth.write_enabled = false;
        capPdesc.cull_mode = SG_CULLMODE_FRONT;
        capPdesc.face_winding = SG_FACEWINDING_CCW;
        capPdesc.sample_count = 1;
        capPdesc.label = "highlight_capsule_pipeline";
        s_capsule.pipeline = sg_make_pipeline(capPdesc);

        // Hull mask pipeline
#if WEB || __ANDROID__
        s_hull.shader = sg_make_shader(HullWebSh.mask_hull_prog_shader_desc(sg_query_backend()));
#else
        s_hull.shader = sg_make_shader(HullSh.mask_hull_prog_shader_desc(sg_query_backend()));
#endif

#if WEB || __ANDROID__
        s_hull.instBuf = MakeInstanceBuffer((nuint)(MAX_HIGHLIGHTS_PER_KIND * sizeof(HullSh.mask_hull_instance_t)), "highlight_hull_instances");
#else
        sg_buffer_desc hullBufDesc = default;
        hullBufDesc.usage.storage_buffer = true;
        hullBufDesc.usage.stream_update = true;
        hullBufDesc.size = (nuint)(MAX_HIGHLIGHTS_PER_KIND * sizeof(HullSh.mask_hull_instance_t));
        hullBufDesc.label = "highlight_hull_instances";
        s_hull.instBuf = sg_make_buffer(hullBufDesc);

        sg_view_desc hullViewDesc = default;
        hullViewDesc.storage_buffer.buffer = s_hull.instBuf;
        hullViewDesc.label = "highlight_hull_instances_view";
        s_hull.instView = sg_make_view(hullViewDesc);
#endif

        sg_pipeline_desc hullPdesc = default;
        hullPdesc.shader = s_hull.shader;
        // Geometry registry vbo is interleaved {position(3), normal(3)}, keep
        // the stride matching the lit geom vbo so this pipeline can share it.
        // in_normal is declared by the lit shader at offset 12 but unused here.
        // The shader doesn't declare it so the binding is skipped to match.
        hullPdesc.layout.buffers[0].stride = sizeof(float) * 6;
        hullPdesc.layout.attrs[HullSh.ATTR_mask_hull_prog_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        hullPdesc.layout.attrs[HullSh.ATTR_mask_hull_prog_in_pos].buffer_index = 0;
        hullPdesc.layout.attrs[HullSh.ATTR_mask_hull_prog_in_pos].offset = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref hullPdesc, INSTANCE_SLOT, sizeof(HullSh.mask_hull_instance_t), HullWebSh.ATTR_mask_hull_prog_inst_xform_row0, 4);
#endif
        hullPdesc.index_type = SG_INDEXTYPE_UINT32;
        hullPdesc.colors[0].pixel_format = SG_PIXELFORMAT_R8;
        hullPdesc.color_count = 1;
        hullPdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        hullPdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        hullPdesc.depth.write_enabled = false;
        hullPdesc.cull_mode = SG_CULLMODE_BACK;
        hullPdesc.face_winding = SG_FACEWINDING_CCW;
        hullPdesc.sample_count = 1;
        hullPdesc.label = "highlight_hull_pipeline";
        s_hull.pipeline = sg_make_pipeline(hullPdesc);

        s_uiInitialized = true;
    }

    private static void DestroyMaskPipeline(ref MaskPipeline m)
    {
        sg_destroy_pipeline(m.pipeline);
        m.pipeline.id = 0;
        sg_destroy_view(m.instView);
        m.instView.id = 0;
        sg_destroy_buffer(m.instBuf);
        m.instBuf.id = 0;
        sg_destroy_shader(m.shader);
        m.shader.id = 0;
    }

    public static void HighlightMaskShutdown()
    {
        if (!s_uiInitialized)
            return;

        DestroyMaskPipeline(ref s_hull);
        DestroyMaskPipeline(ref s_capsule);
        DestroyMaskPipeline(ref s_sphere);

        s_uiInitialized = false;
    }

    // Reset per-frame counts. Called from ResetFrameArena.
    public static void HighlightMaskBeginFrame()
    {
        s_sphere.count = 0;
        s_capsule.count = 0;
        s_hull.count = 0;
    }

    // True when at least one shape was submitted this frame. Lets the caller
    // skip mask + outline passes entirely on the common empty case.
    public static bool HasHighlightMaskContent()
    {
        return (s_sphere.count + s_capsule.count + s_hull.count) > 0;
    }

    // Append API

    // Append a highlighted sphere. transform supplies the world-space center via
    // its translation, rotation is ignored (a sphere is rotationally invariant
    // for silhouette purposes). Drops on overflow.
    public static void AppendHighlightSphere(b3Transform transform, float radius, HighlightKind kind)
    {
        if (kind == HIGHLIGHT_KIND_NONE)
            return;
        if (s_sphere.count >= MAX_HIGHLIGHTS_PER_KIND)
        {
            return;
        }
        ref SphereSh.mask_sphere_instance_t inst = ref s_sphereCpu[s_sphere.count++];
        // transform's translation is the world-space center.
        inst.center_radius = MakeVec4(transform.p.x, transform.p.y, transform.p.z, radius);
        inst.kind = MakeVec4((float)kind, 0.0f, 0.0f, 0.0f);
    }

    // Append a highlighted capsule. transform follows the same convention as
    // AppendCapsule (rotation places local +X along the long axis,
    // translation is the capsule center). halfLength and radius are
    // world-space scalars. Drops on overflow.
    public static void AppendHighlightCapsule(b3Transform transform, float halfLength, float radius, HighlightKind kind)
    {
        if (kind == HIGHLIGHT_KIND_NONE)
            return;
        if (s_capsule.count >= MAX_HIGHLIGHTS_PER_KIND)
        {
            return;
        }
        ref CapsuleSh.mask_capsule_instance_t inst = ref s_capsuleCpu[s_capsule.count++];
        // 3x4 affine row layout: row i = (R_i0, R_i1, R_i2, t_i).
        Mat4 m = MakeMat4FromTransform(transform, b3Vec3_one);
        inst.xform_row0 = MakeVec4(m.cx.x, m.cy.x, m.cz.x, m.cw.x);
        inst.xform_row1 = MakeVec4(m.cx.y, m.cy.y, m.cz.y, m.cw.y);
        inst.xform_row2 = MakeVec4(m.cx.z, m.cy.z, m.cz.z, m.cw.z);
        inst.prms = MakeVec4(halfLength, radius, (float)kind, 0.0f);
    }

    // Append highlighted geometry (hull, mesh, or height field). handle resolves
    // to a registered geometry (vbo/ibo). transform + scale match AppendMesh,
    // rotation matters because the geometry isn't rotationally symmetric.
    // Drops on overflow.
    public static void AppendHighlightGeometry(MeshHandle handle, b3Transform transform, b3Vec3 scale, HighlightKind kind)
    {
        if (kind == HIGHLIGHT_KIND_NONE)
            return;
        if (s_hull.count >= MAX_HIGHLIGHTS_PER_KIND)
        {
            return;
        }
        if (!GetMeshBuffers(handle, out MeshBuffers gb))
        {
            return; // stale or invalid handle, skip silently
        }
        int index = s_hull.count++;
        ref HullSh.mask_hull_instance_t inst = ref s_hullCpu[index];
        Mat4 m = MakeMat4FromTransform(transform, b3Vec3_one);
        inst.xform_row0 = MakeVec4(m.cx.x, m.cy.x, m.cz.x, m.cw.x);
        inst.xform_row1 = MakeVec4(m.cx.y, m.cy.y, m.cz.y, m.cw.y);
        inst.xform_row2 = MakeVec4(m.cx.z, m.cy.z, m.cz.z, m.cw.z);
        inst.scale_kind = MakeVec4(scale.x, scale.y, scale.z, (float)kind);
        s_hullDraws[index].vbo = gb.vbo;
        s_hullDraws[index].ibo = gb.ibo;
        s_hullDraws[index].indexCount = gb.indexCount;
    }

    // Submit

    // Open a single-sample render pass against (maskAttachView,
    // depthAttachView), clear the mask to 0, and rasterize all submitted
    // highlights. No-op when no highlights were submitted.
    public static void SubmitHighlightMask(int width, int height, in Mat4 viewProj, b3Vec3 cameraPosWorld, sg_view maskAttachView,
        sg_view depthAttachView)
    {
        if (!s_uiInitialized)
            return;
        if (!HasHighlightMaskContent())
            return;

        sg_pass pass = default;
        pass.action.colors[0].load_action = SG_LOADACTION_CLEAR;
        pass.action.colors[0].clear_value.r = 0.0f;
        pass.action.colors[0].clear_value.g = 0.0f;
        pass.action.colors[0].clear_value.b = 0.0f;
        pass.action.colors[0].clear_value.a = 0.0f;
        pass.action.colors[0].store_action = SG_STOREACTION_STORE;
        pass.action.depth.load_action = SG_LOADACTION_LOAD;
        pass.action.depth.store_action = SG_STOREACTION_DONTCARE;
        pass.attachments.colors[0] = maskAttachView;
        pass.attachments.depth_stencil = depthAttachView;
        pass.label = "highlight_mask_pass";
        sg_push_debug_group("highlight_mask");
        sg_begin_pass(pass);
        sg_apply_viewport(0, 0, width, height, true);

        sg_buffer cubeVbuf = GetCubeProxyVertexBuffer();
        sg_buffer cubeIbuf = GetCubeProxyIndexBuffer();
        int cubeCount = GetCubeProxyIndexCount();

        // Spheres
        if (s_sphere.count > 0)
        {
            fixed (SphereSh.mask_sphere_instance_t* cpu = s_sphereCpu)
            {
                sg_range upload;
                upload.ptr = cpu;
                upload.size = (nuint)(s_sphere.count * sizeof(SphereSh.mask_sphere_instance_t));
                sg_update_buffer(s_sphere.instBuf, upload);
            }

            sg_apply_pipeline(s_sphere.pipeline);

            sg_bindings b = default;
            b.vertex_buffers[0] = cubeVbuf;
            b.index_buffer = cubeIbuf;
#if WEB || __ANDROID__
            b.vertex_buffers[INSTANCE_SLOT] = s_sphere.instBuf;
#else
            b.views[SphereSh.VIEW_mask_sphere_instances] = s_sphere.instView;
#endif
            sg_apply_bindings(b);

            SphereSh.mask_sphere_ub_frame_t uf = default;
            uf.view_proj = viewProj;
            sg_apply_uniforms(SphereSh.UB_mask_sphere_ub_frame,
                new sg_range { ptr = &uf, size = (nuint)sizeof(SphereSh.mask_sphere_ub_frame_t) });

            SphereSh.mask_sphere_ub_pass_t up = default;
            up.view_proj = viewProj;
            up.camera_pos = MakeVec4(cameraPosWorld.x, cameraPosWorld.y, cameraPosWorld.z, 0.0f);
            sg_apply_uniforms(SphereSh.UB_mask_sphere_ub_pass,
                new sg_range { ptr = &up, size = (nuint)sizeof(SphereSh.mask_sphere_ub_pass_t) });

            sg_draw(0, (uint)cubeCount, (uint)s_sphere.count);
        }

        // Capsules
        if (s_capsule.count > 0)
        {
            fixed (CapsuleSh.mask_capsule_instance_t* cpu = s_capsuleCpu)
            {
                sg_range upload;
                upload.ptr = cpu;
                upload.size = (nuint)(s_capsule.count * sizeof(CapsuleSh.mask_capsule_instance_t));
                sg_update_buffer(s_capsule.instBuf, upload);
            }

            sg_apply_pipeline(s_capsule.pipeline);

            sg_bindings b = default;
            b.vertex_buffers[0] = cubeVbuf;
            b.index_buffer = cubeIbuf;
#if WEB || __ANDROID__
            b.vertex_buffers[INSTANCE_SLOT] = s_capsule.instBuf;
#else
            b.views[CapsuleSh.VIEW_mask_capsule_instances] = s_capsule.instView;
#endif
            sg_apply_bindings(b);

            CapsuleSh.mask_capsule_ub_frame_t uf = default;
            uf.view_proj = viewProj;
            sg_apply_uniforms(CapsuleSh.UB_mask_capsule_ub_frame,
                new sg_range { ptr = &uf, size = (nuint)sizeof(CapsuleSh.mask_capsule_ub_frame_t) });

            CapsuleSh.mask_capsule_ub_pass_t up = default;
            up.view_proj = viewProj;
            up.camera_pos = MakeVec4(cameraPosWorld.x, cameraPosWorld.y, cameraPosWorld.z, 0.0f);
            sg_apply_uniforms(CapsuleSh.UB_mask_capsule_ub_pass,
                new sg_range { ptr = &up, size = (nuint)sizeof(CapsuleSh.mask_capsule_ub_pass_t) });

            sg_draw(0, (uint)cubeCount, (uint)s_capsule.count);
        }

        // Hulls
        if (s_hull.count > 0)
        {
            fixed (HullSh.mask_hull_instance_t* cpu = s_hullCpu)
            {
                sg_range upload;
                upload.ptr = cpu;
                upload.size = (nuint)(s_hull.count * sizeof(HullSh.mask_hull_instance_t));
                sg_update_buffer(s_hull.instBuf, upload);
            }

            sg_apply_pipeline(s_hull.pipeline);

            HullSh.mask_hull_ub_frame_t uf = default;
            uf.view_proj = viewProj;
            sg_apply_uniforms(HullSh.UB_mask_hull_ub_frame,
                new sg_range { ptr = &uf, size = (nuint)sizeof(HullSh.mask_hull_ub_frame_t) });

            // One draw per hull, each binds its own (vbo, ibo) but shares the
            // mask hull instance storage view. inst_base picks the slot.
            sg_buffer currentVbo = default;
            sg_buffer currentIbo = default;
            for (int i = 0; i < s_hull.count; ++i)
            {
                HullDraw d = s_hullDraws[i];
#if WEB || __ANDROID__
                if (true) // the instance offset changes every draw
                {
                    sg_bindings b = default;
                    b.vertex_buffers[0] = d.vbo;
                    b.index_buffer = d.ibo;
                    b.vertex_buffers[INSTANCE_SLOT] = s_hull.instBuf;
                    b.vertex_buffer_offsets[INSTANCE_SLOT] = i * sizeof(HullSh.mask_hull_instance_t);
#else
                if (d.vbo.id != currentVbo.id || d.ibo.id != currentIbo.id)
                {
                    sg_bindings b = default;
                    b.vertex_buffers[0] = d.vbo;
                    b.index_buffer = d.ibo;
                    b.views[HullSh.VIEW_mask_hull_instances] = s_hull.instView;
#endif
                    sg_apply_bindings(b);
                    currentVbo = d.vbo;
                    currentIbo = d.ibo;
                }
                HullSh.mask_hull_ub_draw_t ud = default;
                ud.inst_base[0] = i;
                sg_apply_uniforms(HullSh.UB_mask_hull_ub_draw,
                    new sg_range { ptr = &ud, size = (nuint)sizeof(HullSh.mask_hull_ub_draw_t) });
                sg_draw(0, (uint)d.indexCount, 1);
            }
        }

        sg_end_pass();
        sg_pop_debug_group();
    }
}
