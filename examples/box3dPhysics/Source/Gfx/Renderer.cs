// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/renderer.h + renderer.c.

using static Sokol.SG.sg_backend;
using static Sokol.SG.sg_blend_factor;
using static Sokol.SG.sg_blend_op;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_face_winding;
using static Sokol.SG.sg_index_type;
using static Sokol.SG.sg_load_action;
using static Sokol.SG.sg_store_action;
using static Sokol.SG.sg_vertex_format;
using static capsule_shader_cs_capsule.Shaders;
using static cube_shader_cs.Shaders;
using static depth_only_capsule_shader_cs_depth_only_capsule.Shaders;
using static depth_only_cube_shader_cs_depth_only_cube.Shaders;
using static depth_only_geom_shader_cs_depth_only_geom.Shaders;
using static depth_only_sphere_shader_cs_depth_only_sphere.Shaders;
using static geom_shader_cs_geom.Shaders;
using static shadow_caster_capsule_shader_cs_shadow_capsule.Shaders;
using static shadow_caster_cube_shader_cs_shadow_cube.Shaders;
using static shadow_caster_geom_shader_cs_shadow_geom.Shaders;
using static shadow_caster_sphere_shader_cs_shadow_sphere.Shaders;
using static sphere_shader_cs_sphere.Shaders;
#if WEB || __ANDROID__
// WebGL2: the storage-buffer shaders above only provide the shared C# types and slot constants on WEB; the programs
// are their per-instance-vertex-attribute variants (shaders/web, see WebInstancing.cs).
using static Box3DSamples.WebInstancing;
using CubeWebSh = cube_web_shader_cs.Shaders;
using SphereWebSh = sphere_web_shader_cs_sphere.Shaders;
using CapsuleWebSh = capsule_web_shader_cs_capsule.Shaders;
using GeomWebSh = geom_web_shader_cs_geom.Shaders;
using ShadowCubeWebSh = shadow_caster_cube_web_shader_cs_shadow_cube.Shaders;
using ShadowSphereWebSh = shadow_caster_sphere_web_shader_cs_shadow_sphere.Shaders;
using ShadowCapsuleWebSh = shadow_caster_capsule_web_shader_cs_shadow_capsule.Shaders;
using ShadowGeomWebSh = shadow_caster_geom_web_shader_cs_shadow_geom.Shaders;
using DepthOnlyCubeWebSh = depth_only_cube_web_shader_cs_depth_only_cube.Shaders;
using DepthOnlySphereWebSh = depth_only_sphere_web_shader_cs_depth_only_sphere.Shaders;
using DepthOnlyCapsuleWebSh = depth_only_capsule_web_shader_cs_depth_only_capsule.Shaders;
using DepthOnlyGeomWebSh = depth_only_geom_web_shader_cs_depth_only_geom.Shaders;
#endif

namespace Box3DSamples;

public struct FrameInput
{
    public Mat4 view;
    public Mat4 viewInv;
    public Mat4 proj;
    public Mat4 projInv;
    public b3Vec3 cameraPosition;

    // World-space position of the relative render frame's origin (the draw
    // origin the host shifts to the camera each frame). Shapes render relative
    // to it, so the ground grid adds it back to recover absolute world XZ and
    // stay locked to the world instead of sliding with the camera. Used full
    // precision for the origin axes, which fade out far from the world origin.
    public b3Vec3 drawOrigin;

    // Draw origin XZ wrapped to the grid period (10 cells) in double before it
    // narrows. The grid pattern repeats over this period, so the wrapped offset
    // reproduces the same lines while staying small enough for a float to
    // resolve a 1 m cell out at planetary distance.
    public b3Vec2 gridWrap;

    // seconds since InitRenderer
    public float time;

    // 0 = lit, 1 = view-space depth grayscale, 2 = CSM cascade index,
    // 3 = view-space normal (RGB, [-1,1] mapped to [0,1]),
    // 4 = raw GTAO ambient-occlusion (grayscale, post-upsample).
    public int debugMode;

    // cascade passes still clear to depth=1.0
    public bool disableShadows;

    // depth pre-pass + trace + upsample skipped
    // the full-res AO target is cleared to 1.0 (no occlusion) instead
    public bool disableAmbientOcclusion;

    // Simulation up axis. The camera folds the sim->display map into the
    // view transform, but the procedural sky reconstructs directions in sim
    // space, so it needs the up axis to orient the Preetham model.
    public bool zUp;
}

// Directional light. The renderer owns one. Defaults are set in InitRenderer:
// dirToSun normalized from (0.5, 0.8, 0.4), color (1.0, 0.95, 0.85),
// ambient 0.10. Apps can override via SetSun before any draw call.
// dirToSun is normalized internally, caller need not pre-normalize.
public struct Sun
{
    public b3Vec3 dirToSun; // world-space direction TO the sun
    public b3Vec3 color;    // RGB intensity, multiplied by N.L for direct light
    public float ambient;   // ambient strength added to direct light (0..1 typical)
    public float strength;  // multiplies color [0,1]
}

// C: anonymous typedef struct { ... } RenderStats.
public struct RenderStats
{
    public int cubeCount;
    public int sphereCount;
    public int capsuleCount;
    public int cubeCountXp;
    public int sphereCountXp;
    public int capsuleCountXp;
    public int geomInstanceCount; // sum across all draw spans (opaque)
    public int geomInstanceCountXp;
    public int geomSpanCount;
    public int lineCount;
    public int pointCount;
    public int drawCallCount;     // approximate, one per non-empty shape stream + spans
    public float frameTimeMs;     // last RenderFrame cost
}

// Last-frame camera latch. Populated at the top of RenderFrame /
// RenderFrameOffscreen so post-scene consumers (e.g. the in-world text
// overlay) can project world positions to screen pixels using the same
// matrices the scene was rasterized with. viewportW/H are in pixels,
// matching the framebuffer the scene rendered to.
public struct CameraState
{
    public Mat4 view;
    public Mat4 viewInv;
    public Mat4 proj;
    public Mat4 projInv;
    public int viewportW;
    public int viewportH;
}

public static unsafe partial class Renderer
{
    // Shape instance arena sizes
    private const int SHAPE_CAPACITY = 65536;

    // Transparent shape instance arena sizes
    private const int TRANSPARENT_SHAPE_CAPACITY = 1024;

    // Alignment for the instance arenas: the GPU-side layout is float4 rows.
    private const nuint INSTANCE_ALIGN = 16;

    private struct RendererState
    {
        // Unit cube shared by cubes, spheres, and capsules
        public sg_buffer vbuf; // 8 unit-cube positions
        public sg_buffer ibuf; // 36 indices

        // Cube pipeline + per-instance storage.
        public sg_buffer cubeInstBuf;
        public sg_view cubeInstView;
        public sg_shader cubeShader;
        public sg_pipeline cubePipeline;

        // Sphere-impostor pipeline + per-instance storage.
        public sg_buffer sphereInstBuf;
        public sg_view sphereInstView;
        public sg_shader sphereShader;
        public sg_pipeline spherePipeline;

        // Capsule-impostor pipeline + per-instance storage.
        public sg_buffer capsuleInstBuf;
        public sg_view capsuleInstView;
        public sg_shader capsuleShader;
        public sg_pipeline capsulePipeline;

        // Triangle-geometry pipeline (hulls, meshes, heightfields). Per-instance
        // storage and per-geometry vbo/ibo live inside the geometry_registry.
        public sg_shader geomShader;
        public sg_pipeline geomPipeline;
        // Front-cull sibling for mirror-scaled (negative determinant) instances.
        public sg_pipeline geomPipelineMirror;

        // Shadow caster pipeline (cube). Reuses cubeInstBuf, caster and lit
        // pipelines share the same per-instance data, just sample different
        // ub_frame matrices.
        public sg_shader shadowCubeShader;
        public sg_pipeline shadowCubePipeline;

        // Shadow caster pipeline (geom). Reuses the geom registry's per-entry
        // vbo/ibo + global instance buffer, one draw per entry per cascade,
        // mirroring the lit geom path.
        public sg_shader shadowGeomShader;
        public sg_pipeline shadowGeomPipeline;
        public sg_pipeline shadowGeomPipelineMirror;

        // Shadow caster pipelines (sphere, capsule). Both rasterize the same
        // bounding proxy the lit impostor uses and ray-cast the exact surface,
        // so they borrow the cube's vbuf/ibuf and share the lit pipeline's
        // instance buffers.
        public sg_shader shadowSphereShader;
        public sg_pipeline shadowSpherePipeline;
        public sg_shader shadowCapsuleShader;
        public sg_pipeline shadowCapsulePipeline;

        // depth-only pre-pass: dedicated shaders that write positive
        // linear view-space depth into an R32F color attachment. The
        // transient D32F depth attachment is bound alongside for early-Z and
        // closest-fragment selection only, it is never sampled.
        public sg_shader depthOnlyCubeShader;
        public sg_pipeline depthOnlyCubePipeline;
        public sg_shader depthOnlySphereShader;
        public sg_pipeline depthOnlySpherePipeline;
        public sg_shader depthOnlyCapsuleShader;
        public sg_pipeline depthOnlyCapsulePipeline;
        public sg_shader depthOnlyGeomShader;
        public sg_pipeline depthOnlyGeomPipeline;
        public sg_pipeline depthOnlyGeomPipelineMirror;

        public int errorCount;

        // Per-shape frame arenas. One bump allocator per stream so a stream's
        // entries stay contiguous regardless of how callers interleave DrawCube,
        // DrawSphere, etc. The GPU upload reads each as a single span.
        public Arena cubeArena;
        public cube_instance_t* cubeBase;
        public nuint cubeCount;
        public Arena sphereArena;
        public sphere_instance_t* sphereBase;
        public nuint sphereCount;
        public Arena capsuleArena;
        public capsule_instance_t* capsuleBase;
        public nuint capsuleCount;

        // transparent arenas. Parallel to the opaque arenas above, a single
        // instance never lives in both. Each gets its own GPU buffer + view +
        // pipeline so the opaque path stays byte-identical when no transparent
        // shapes are submitted (no extra apply_bindings, no extra apply_uniforms).
        public Arena cubeArenaXp;
        public cube_instance_t* cubeBaseXp;
        public nuint cubeCountXp;
        public Arena sphereArenaXp;
        public sphere_instance_t* sphereBaseXp;
        public nuint sphereCountXp;
        public Arena capsuleArenaXp;
        public capsule_instance_t* capsuleBaseXp;
        public nuint capsuleCountXp;

        // transparent pipelines + GPU instance buffers. Same shaders as the
        // opaque variants, only blend/depth/sample state differs.
        public sg_buffer cubeInstBufXp;
        public sg_view cubeInstViewXp;
        public sg_pipeline cubePipelineXp;
        public sg_buffer sphereInstBufXp;
        public sg_view sphereInstViewXp;
        public sg_pipeline spherePipelineXp;
        public sg_buffer capsuleInstBufXp;
        public sg_view capsuleInstViewXp;
        public sg_pipeline capsulePipelineXp;
        public sg_pipeline geomPipelineXp;

        // Directional light. Persists across frames, SetSun replaces it.
        // Read by DrawScene to populate the lit shaders' ub_pass blocks.
        public Sun sun;

        // AgX exposure stop. Applied as pow(2, ev) by the tonemap pass on
        // the resolved HDR scene color. Default set in InitRenderer, SetExposure
        // overrides.
        public float exposureEv;

        // AgX-look saturation applied by the tonemap pass after the sigmoid.
        // 1.0 = identity (stock AgX Standard look). SetToneMapSaturation
        // overrides, default set in InitRenderer.
        public float tonemapSaturation;

        // IBL master switch for the lit shapes' ambient term. true = image-
        // based lighting from the sky, false = legacy flat ambient
        // (base_color * sun.ambient). Packed into every lit pipeline's
        // ub_pass.ibl_params.y each frame.
        public bool iblEnabled;

        // output color format. Captured at InitRenderer from env.defaults.color_format
        // and used as the tonemap pipeline cache key for the swapchain path.
        // Offscreen callers pass their own format through RenderFrameOffscreen.
        public sg_pixel_format swapchainColorFormat;

        // Preetham turbidity. Single source of truth for both the sky pass and
        // the IBL cubemap rebuild. Default 2.2 (spec). SetSkyTurbidity marks
        // IBL dirty.
        public float turbidity;

        // edge overlay knobs. Default off (edgesDefaultParams), SetEdgeOverlayParams
        // overrides. Consumed by the edge pass each frame.
        public EdgeOverlayParams edgeOverlay;

        // highlight outline knobs. Defaults from GetDefaultHighlightParams(),
        // SetHighlightParams overrides. Consumed by the outline pass each
        // frame. The mask pass itself is unconditional, it only runs when the
        // adapter submits any hover/select instances.
        public HighlightParams highlight;

        // stats snapshot from the last completed frame. Populated at the
        // end of RenderFrame / RenderFrameOffscreen.
        public RenderStats stats;

        // last-frame camera state for post-scene consumers (the in-world text
        // overlay). Latched at the top of each render entry point.
        public CameraState cameraState;
    }

    private static RendererState s_gfx;

    // C: fprintf(stderr, ...) per message. Forwarded to the Sokol.NET logger (the native slog) and
    // counted like the C, so GetRenderErrorCount reports panics + errors.
    [UnmanagedCallersOnly]
    private static void OnSokolLog(byte* tag, uint logLevel, uint logItemId, byte* message, uint lineNr, byte* filename,
        void* userData)
    {
        SLog.slog_func_native(
            Marshal.PtrToStringUTF8((IntPtr)tag) ?? "?",
            logLevel,
            logItemId,
            Marshal.PtrToStringUTF8((IntPtr)message) ?? "(no message)",
            lineNr,
            Marshal.PtrToStringUTF8((IntPtr)filename) ?? "?",
            null);
        if (logLevel <= 1)
        {
            s_gfx.errorCount++;
        }
    }

    // Cube geometry
    // 8 corners of a unit cube centered at origin (half-extent 0.5). Per-vertex
    // data is just position, flat shading is recovered in the fragment shader
    // via dFdx/dFdy of view-space position, so no per-vertex normals are needed.
    private static readonly float[] CUBE_VERTS =
    {
        -0.5f, -0.5f, -0.5f, // 0: (-,-,-)
        0.5f, -0.5f, -0.5f,  // 1: (+,-,-)
        -0.5f, 0.5f, -0.5f,  // 2: (-,+,-)
        0.5f, 0.5f, -0.5f,   // 3: (+,+,-)
        -0.5f, -0.5f, 0.5f,  // 4: (-,-,+)
        0.5f, -0.5f, 0.5f,   // 5: (+,-,+)
        -0.5f, 0.5f, 0.5f,   // 6: (-,+,+)
        0.5f, 0.5f, 0.5f,    // 7: (+,+,+)
    };

    // CCW outward winding, pipeline cull mode = BACK, face_winding = CCW.
    private static readonly ushort[] CUBE_INDICES =
    {
        0, 4, 6, 0, 6, 2, // -X
        1, 3, 7, 1, 7, 5, // +X
        0, 1, 5, 0, 5, 4, // -Y
        2, 6, 7, 2, 7, 3, // +Y
        0, 2, 3, 0, 3, 1, // -Z
        4, 5, 7, 4, 7, 6, // +Z
    };

    // C: sizeof(CUBE_INDICES) / sizeof(CUBE_INDICES[0])
    private const uint CUBE_INDEX_COUNT = 36;

    // Debug-group names, built once (C snprintf's them per frame into a stack buffer).
    private static readonly string[] s_cascadeMarkers = MakeCascadeMarkers("shadow_cascade_%d");
    private static readonly string[] s_cascadeClearMarkers = MakeCascadeMarkers("shadow_cascade_%d_clear");

    private static string[] MakeCascadeMarkers(string fmt)
    {
        string[] r = new string[SHADOW_CASCADE_COUNT];
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
        {
            r[i] = CFormat.Format(fmt, i);
        }
        return r;
    }

    // C: &SG_RANGE( x ) on a local uniform block.
    private static sg_range RangeOf<T>(T* p) where T : unmanaged
    {
        return new sg_range { ptr = p, size = (nuint)sizeof(T) };
    }

    // On the GL backend, set clip-space Z to [0,1] so the rasterizer's
    // gl_FragCoord.z matches what the impostor shaders write into gl_FragDepth
    // (hit_clip.z / hit_clip.w). Default GL clip space is [-1,1], remapped by
    // the rasterizer to [0.5,1] when fed our mat4Perspective projection,
    // which leaves cube depths biased above sphere/capsule depths and breaks
    // the GREATER reverse-Z compare across rasterized/gl_FragDepth draws.
    // D3D11 and Metal are natively [0,1] in clip space, so this is a no-op there.
    // PORT NOTE: the C `#if defined( SOKOL_GLCORE )` block (ConfigureGLClipControl: dlopen libGL.so.1 +
    // glClipControl(GL_LOWER_LEFT, GL_ZERO_TO_ONE), aborting if missing; LogGLDeviceInfo: glGetString) is not
    // ported yet. The Mac (Metal) path does not need it. For the Linux GL path, call glClipControl right after
    // sg_setup (via NativeLibrary.Load("libGL.so.1") + GetExport). GLES3/WebGL2 have no glClipControl at all,
    // so those targets need a different reverse-Z strategy (e.g. a [-1,1] projection variant).

    // public API
    public static void InitRenderer(in sg_environment env)
    {
        sg_desc desc = default;
        desc.environment = env;
        desc.logger.func = &OnSokolLog;

        // Sokol's default buffer/view pools are 128/256, which exhausts on scenes that register many unique geometries.
        // The geometry registry holds up to MAX_REGISTRY_ENTRIES (4096) entries, each consuming 3 buffers (vertex,
        // index, edge) and 1 edge view. Size the pools past 4096 entries worth so the registry cap, which degrades
        // gracefully, is the binding limit rather than a sokol pool assert. Pool slots are small structs, a few MB total.
        desc.buffer_pool_size = 16384;
        desc.view_pool_size = 8192;
        // PORT: the native samples leave these at sokol's defaults (128/64/32/64). The C# host also creates a
        // NanoVG context (Sokol.GUI) on the same sg context after InitRenderer, so leave generous room.
        desc.image_pool_size = 1024;
        desc.sampler_pool_size = 512;
        desc.shader_pool_size = 512;
        desc.pipeline_pool_size = 1024;
        sg_setup(in desc);

        // C: #if defined( SOKOL_GLCORE ) ConfigureGLClipControl(); LogGLDeviceInfo(); #endif -- see PORT NOTE above.

        sg_buffer_desc vdesc = default;
        vdesc.usage.vertex_buffer = true;
        fixed (float* verts = CUBE_VERTS)
        {
            vdesc.data.ptr = verts;
            vdesc.data.size = (nuint)(CUBE_VERTS.Length * sizeof(float));
            vdesc.label = "cube_verts";
            s_gfx.vbuf = sg_make_buffer(in vdesc);
        }

        sg_buffer_desc idesc = default;
        idesc.usage.index_buffer = true;
        fixed (ushort* indices = CUBE_INDICES)
        {
            idesc.data.ptr = indices;
            idesc.data.size = (nuint)(CUBE_INDICES.Length * sizeof(ushort));
            idesc.label = "cube_indices";
            s_gfx.ibuf = sg_make_buffer(in idesc);
        }

        // Cube pipeline
#if WEB || __ANDROID__
        s_gfx.cubeInstBuf = MakeInstanceBuffer((nuint)SHAPE_CAPACITY * (nuint)sizeof(cube_instance_t), "cube_instances");
#else
        sg_buffer_desc cubeInstDesc = default;
        cubeInstDesc.usage.storage_buffer = true;
        cubeInstDesc.usage.stream_update = true;
        cubeInstDesc.size = (nuint)SHAPE_CAPACITY * (nuint)sizeof(cube_instance_t);
        cubeInstDesc.label = "cube_instances";
        s_gfx.cubeInstBuf = sg_make_buffer(in cubeInstDesc);

        sg_view_desc cubeViewDesc = default;
        cubeViewDesc.storage_buffer.buffer = s_gfx.cubeInstBuf;
        cubeViewDesc.label = "cube_instances_view";
        s_gfx.cubeInstView = sg_make_view(in cubeViewDesc);
#endif

#if WEB || __ANDROID__
        s_gfx.cubeShader = sg_make_shader(CubeWebSh.cube_shader_desc(sg_query_backend()));
#else
        s_gfx.cubeShader = sg_make_shader(cube_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc cubePdesc = default;
        cubePdesc.shader = s_gfx.cubeShader;
        cubePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        cubePdesc.layout.attrs[ATTR_cube_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        cubePdesc.layout.attrs[ATTR_cube_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref cubePdesc, INSTANCE_SLOT, sizeof(cube_instance_t), CubeWebSh.ATTR_cube_inst_xform_row0, 5);
#endif
        cubePdesc.index_type = SG_INDEXTYPE_UINT16;
        // Color attachment is the HDR scene target (RGBA16F MSAA, resolved
        // single-sample for the tonemap pass). Depth format mirrors the
        // environment's default, sokol_app reports DEPTH_STENCIL on every
        // backend, and the scene target's MSAA depth image uses the same.
        cubePdesc.colors[0].pixel_format = SG_PIXELFORMAT_RGBA16F;
        cubePdesc.color_count = 1;
        cubePdesc.depth.pixel_format = env.defaults.depth_format;
        cubePdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        cubePdesc.depth.write_enabled = true;
        cubePdesc.cull_mode = SG_CULLMODE_BACK;
        cubePdesc.face_winding = SG_FACEWINDING_CCW;
        cubePdesc.sample_count = SCENE_SAMPLE_COUNT;
        cubePdesc.label = "cube_pipeline";
        s_gfx.cubePipeline = sg_make_pipeline(in cubePdesc);

        // Sphere-impostor pipeline
        // Reuses cube vbuf/ibuf for the bounding-cube proxy. Cull mode FRONT,
        // the sphere lives entirely inside the proxy, so the back faces are
        // strictly closer to the camera than the front ones, raster the back
        // faces and the impostor still draws the same image while staying
        // visible when the camera is inside the proxy AABB but outside the
        // sphere itself. (Front-face cull is the standard impostor trick).
#if WEB || __ANDROID__
        s_gfx.sphereInstBuf = MakeInstanceBuffer((nuint)SHAPE_CAPACITY * (nuint)sizeof(sphere_instance_t), "sphere_instances");
#else
        sg_buffer_desc sphereInstDesc = default;
        sphereInstDesc.usage.storage_buffer = true;
        sphereInstDesc.usage.stream_update = true;
        sphereInstDesc.size = (nuint)SHAPE_CAPACITY * (nuint)sizeof(sphere_instance_t);
        sphereInstDesc.label = "sphere_instances";
        s_gfx.sphereInstBuf = sg_make_buffer(in sphereInstDesc);

        sg_view_desc sphereViewDesc = default;
        sphereViewDesc.storage_buffer.buffer = s_gfx.sphereInstBuf;
        sphereViewDesc.label = "sphere_instances_view";
        s_gfx.sphereInstView = sg_make_view(in sphereViewDesc);
#endif

#if WEB || __ANDROID__
        s_gfx.sphereShader = sg_make_shader(SphereWebSh.sphere_impostor_shader_desc(sg_query_backend()));
#else
        s_gfx.sphereShader = sg_make_shader(sphere_impostor_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc spherePdesc = default;
        spherePdesc.shader = s_gfx.sphereShader;
        spherePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        spherePdesc.layout.attrs[ATTR_sphere_impostor_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        spherePdesc.layout.attrs[ATTR_sphere_impostor_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref spherePdesc, INSTANCE_SLOT, sizeof(sphere_instance_t), SphereWebSh.ATTR_sphere_impostor_inst_xform_row0, 6);
#endif
        spherePdesc.index_type = SG_INDEXTYPE_UINT16;
        spherePdesc.colors[0].pixel_format = SG_PIXELFORMAT_RGBA16F;
        spherePdesc.color_count = 1;
        spherePdesc.depth.pixel_format = env.defaults.depth_format;
        spherePdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        spherePdesc.depth.write_enabled = true;
        spherePdesc.cull_mode = SG_CULLMODE_FRONT;
        spherePdesc.face_winding = SG_FACEWINDING_CCW;
        spherePdesc.sample_count = SCENE_SAMPLE_COUNT;
        // Analytical silhouette AA: the FS writes a sub-pixel coverage value into
        // alpha (see shaders/shapes/sphere.glsl). At MSAA this maps it to the
        // sample mask. At sample_count=1 alpha-to-coverage would degenerate to an
        // alpha test, which is why the transparent variant turns this back off
        // and relies on the premultiplied alpha blend instead.
        spherePdesc.alpha_to_coverage_enabled = true;
        spherePdesc.label = "sphere_pipeline";
        s_gfx.spherePipeline = sg_make_pipeline(in spherePdesc);

        // Capsule-impostor pipeline
        // Reuses cube vbuf/ibuf for the OBB proxy (the VS scales the unit cube
        // non-uniformly per instance to match each capsule's bounds). Cull mode
        // FRONT, same impostor trick as the sphere pipeline.
#if WEB || __ANDROID__
        s_gfx.capsuleInstBuf = MakeInstanceBuffer((nuint)SHAPE_CAPACITY * (nuint)sizeof(capsule_instance_t), "capsule_instances");
#else
        sg_buffer_desc capsuleInstDesc = default;
        capsuleInstDesc.usage.storage_buffer = true;
        capsuleInstDesc.usage.stream_update = true;
        capsuleInstDesc.size = (nuint)SHAPE_CAPACITY * (nuint)sizeof(capsule_instance_t);
        capsuleInstDesc.label = "capsule_instances";
        s_gfx.capsuleInstBuf = sg_make_buffer(in capsuleInstDesc);

        sg_view_desc capsuleViewDesc = default;
        capsuleViewDesc.storage_buffer.buffer = s_gfx.capsuleInstBuf;
        capsuleViewDesc.label = "capsule_instances_view";
        s_gfx.capsuleInstView = sg_make_view(in capsuleViewDesc);
#endif

#if WEB || __ANDROID__
        s_gfx.capsuleShader = sg_make_shader(CapsuleWebSh.capsule_impostor_shader_desc(sg_query_backend()));
#else
        s_gfx.capsuleShader = sg_make_shader(capsule_impostor_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc capsulePdesc = default;
        capsulePdesc.shader = s_gfx.capsuleShader;
        capsulePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        capsulePdesc.layout.attrs[ATTR_capsule_impostor_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        capsulePdesc.layout.attrs[ATTR_capsule_impostor_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref capsulePdesc, INSTANCE_SLOT, sizeof(capsule_instance_t), CapsuleWebSh.ATTR_capsule_impostor_inst_xform_row0, 6);
#endif
        capsulePdesc.index_type = SG_INDEXTYPE_UINT16;
        capsulePdesc.colors[0].pixel_format = SG_PIXELFORMAT_RGBA16F;
        capsulePdesc.color_count = 1;
        capsulePdesc.depth.pixel_format = env.defaults.depth_format;
        capsulePdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        capsulePdesc.depth.write_enabled = true;
        capsulePdesc.cull_mode = SG_CULLMODE_FRONT;
        capsulePdesc.face_winding = SG_FACEWINDING_CCW;
        capsulePdesc.sample_count = SCENE_SAMPLE_COUNT;
        // Analytical silhouette AA. See spherePdesc above for the rationale.
        capsulePdesc.alpha_to_coverage_enabled = true;
        capsulePdesc.label = "capsule_pipeline";
        s_gfx.capsulePipeline = sg_make_pipeline(in capsulePdesc);

        // Triangle mesh pipeline
        // Real geometry uploaded per-registry-entry, no proxy. Each draw rebinds
        // the entry's vbo/ibo and sets `inst_base` (ub_draw) so the shader can
        // index the global instance buffer. Cull mode BACK, CCW winding, the
        // builders emit CCW outward triangles for hulls and CCW upward for
        // heightfields, mesh winding follows whatever the source data carries.
        CreateMeshRegistry();

#if WEB || __ANDROID__
        s_gfx.geomShader = sg_make_shader(GeomWebSh.geom_triangle_shader_desc(sg_query_backend()));
#else
        s_gfx.geomShader = sg_make_shader(geom_triangle_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc geomPdesc = default;
        geomPdesc.shader = s_gfx.geomShader;
        geomPdesc.layout.buffers[0].stride = sizeof(float) * 6;
        geomPdesc.layout.attrs[ATTR_geom_triangle_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        geomPdesc.layout.attrs[ATTR_geom_triangle_in_pos].buffer_index = 0;
        geomPdesc.layout.attrs[ATTR_geom_triangle_in_pos].offset = 0;
        geomPdesc.layout.attrs[ATTR_geom_triangle_in_normal].format = SG_VERTEXFORMAT_FLOAT3;
        geomPdesc.layout.attrs[ATTR_geom_triangle_in_normal].buffer_index = 0;
        geomPdesc.layout.attrs[ATTR_geom_triangle_in_normal].offset = sizeof(float) * 3;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref geomPdesc, INSTANCE_SLOT, sizeof(geom_instance_t), GeomWebSh.ATTR_geom_triangle_inst_xform_row0, 6);
#endif
        geomPdesc.index_type = SG_INDEXTYPE_UINT32;
        geomPdesc.colors[0].pixel_format = SG_PIXELFORMAT_RGBA16F;
        geomPdesc.color_count = 1;
        geomPdesc.depth.pixel_format = env.defaults.depth_format;
        geomPdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        geomPdesc.depth.write_enabled = true;
        // Back-cull the common case. A mesh instance may carry a negative
        // determinant scale that flips winding, those are partitioned out by the
        // registry and drawn with the front-cull sibling below. The FS faces the
        // shading normal toward the camera, so both pipelines shade correctly.
        geomPdesc.cull_mode = SG_CULLMODE_BACK;
        geomPdesc.face_winding = SG_FACEWINDING_CCW;
        geomPdesc.sample_count = SCENE_SAMPLE_COUNT;
        geomPdesc.label = "geom_pipeline";
        s_gfx.geomPipeline = sg_make_pipeline(in geomPdesc);

        sg_pipeline_desc geomMirrorPdesc = geomPdesc;
        geomMirrorPdesc.cull_mode = SG_CULLMODE_FRONT;
        geomMirrorPdesc.label = "geom_pipeline_mirror";
        s_gfx.geomPipelineMirror = sg_make_pipeline(in geomMirrorPdesc);

        InitShadows();

        // Shadow caster pipeline: cubes
        // Depth-only, color_count=0 means the FS's empty main doesn't need
        // any color attachment. Pixel format must match the shadow depth
        // texture's D32F (SG_PIXELFORMAT_DEPTH). Compare LESS (standard Z, not
        // reverse-Z) and write enabled.
#if WEB || __ANDROID__
        s_gfx.shadowCubeShader = sg_make_shader(ShadowCubeWebSh.shadow_cube_caster_shader_desc(sg_query_backend()));
#else
        s_gfx.shadowCubeShader = sg_make_shader(shadow_cube_caster_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc shadowCubePdesc = default;
        shadowCubePdesc.shader = s_gfx.shadowCubeShader;
        shadowCubePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        shadowCubePdesc.layout.attrs[ATTR_shadow_cube_caster_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        shadowCubePdesc.layout.attrs[ATTR_shadow_cube_caster_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref shadowCubePdesc, INSTANCE_SLOT, sizeof(cube_instance_t), ShadowCubeWebSh.ATTR_shadow_cube_caster_inst_xform_row0, 5);
#endif
        shadowCubePdesc.index_type = SG_INDEXTYPE_UINT16;

        // Depth-only: setting colors[0].pixel_format to NONE is the documented
        // way to force color_count to 0 (sokol treats color_count=0 from the
        // caller as "default to 1").
        shadowCubePdesc.colors[0].pixel_format = SG_PIXELFORMAT_NONE;
        shadowCubePdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        shadowCubePdesc.depth.compare = SG_COMPAREFUNC_LESS;
        shadowCubePdesc.depth.write_enabled = true;
        shadowCubePdesc.cull_mode = SG_CULLMODE_BACK;
        shadowCubePdesc.face_winding = SG_FACEWINDING_CCW;

        // Shadow attachments are single-sample. The env default sample_count is
        // now 4 (lit-path MSAA), so we must override here. Otherwise pipelines
        // pick up the env default and fail validation against shadow passes.
        shadowCubePdesc.sample_count = 1;
        shadowCubePdesc.label = "shadow_cube_pipeline";
        s_gfx.shadowCubePipeline = sg_make_pipeline(in shadowCubePdesc);

        // Shadow caster pipeline: mesh
        // Same depth-only setup as the cube caster. The per-entry vbo/ibo and
        // per-draw inst_base offset come from the geometry_registry, identical
        // to the lit geom pipeline.
#if WEB || __ANDROID__
        s_gfx.shadowGeomShader = sg_make_shader(ShadowGeomWebSh.shadow_geom_caster_shader_desc(sg_query_backend()));
#else
        s_gfx.shadowGeomShader = sg_make_shader(shadow_geom_caster_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc shadowGeomPdesc = default;
        shadowGeomPdesc.shader = s_gfx.shadowGeomShader;

        // Stride matches the lit geom pipeline (position+normal interleaved),
        // but the caster shader only declares in_pos, the normal slot in
        // each vertex is skipped, which is fine.
        shadowGeomPdesc.layout.buffers[0].stride = sizeof(float) * 6;
        shadowGeomPdesc.layout.attrs[ATTR_shadow_geom_caster_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        shadowGeomPdesc.layout.attrs[ATTR_shadow_geom_caster_in_pos].buffer_index = 0;
        shadowGeomPdesc.layout.attrs[ATTR_shadow_geom_caster_in_pos].offset = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref shadowGeomPdesc, INSTANCE_SLOT, sizeof(geom_instance_t), ShadowGeomWebSh.ATTR_shadow_geom_caster_inst_xform_row0, 6);
#endif
        shadowGeomPdesc.index_type = SG_INDEXTYPE_UINT32;
        shadowGeomPdesc.colors[0].pixel_format = SG_PIXELFORMAT_NONE;
        shadowGeomPdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        shadowGeomPdesc.depth.compare = SG_COMPAREFUNC_LESS;
        shadowGeomPdesc.depth.write_enabled = true;
        shadowGeomPdesc.cull_mode = SG_CULLMODE_BACK; // match geom pipeline, mirror runs use the front-cull sibling
        shadowGeomPdesc.face_winding = SG_FACEWINDING_CCW;
        shadowGeomPdesc.sample_count = 1;
        shadowGeomPdesc.label = "shadow_geom_pipeline";
        s_gfx.shadowGeomPipeline = sg_make_pipeline(in shadowGeomPdesc);

        sg_pipeline_desc shadowGeomMirrorPdesc = shadowGeomPdesc;
        shadowGeomMirrorPdesc.cull_mode = SG_CULLMODE_FRONT;
        shadowGeomMirrorPdesc.label = "shadow_geom_pipeline_mirror";
        s_gfx.shadowGeomPipelineMirror = sg_make_pipeline(in shadowGeomMirrorPdesc);

        // Shadow caster pipeline: spheres
        // Rasterizes the bounding cube the lit impostor uses, so it borrows the
        // cube's buffers and vertex format. Culling stays on back faces: the
        // shader's conservative-depth promise only holds while the rasterized
        // surface is the light-facing one.
#if WEB || __ANDROID__
        s_gfx.shadowSphereShader = sg_make_shader(ShadowSphereWebSh.shadow_sphere_caster_shader_desc(sg_query_backend()));
#else
        s_gfx.shadowSphereShader = sg_make_shader(shadow_sphere_caster_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc shadowSpherePdesc = default;
        shadowSpherePdesc.shader = s_gfx.shadowSphereShader;
        shadowSpherePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        shadowSpherePdesc.layout.attrs[ATTR_shadow_sphere_caster_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        shadowSpherePdesc.layout.attrs[ATTR_shadow_sphere_caster_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref shadowSpherePdesc, INSTANCE_SLOT, sizeof(sphere_instance_t), ShadowSphereWebSh.ATTR_shadow_sphere_caster_inst_xform_row0, 6);
#endif
        shadowSpherePdesc.index_type = SG_INDEXTYPE_UINT16;
        shadowSpherePdesc.colors[0].pixel_format = SG_PIXELFORMAT_NONE;
        shadowSpherePdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        shadowSpherePdesc.depth.compare = SG_COMPAREFUNC_LESS;
        shadowSpherePdesc.depth.write_enabled = true;
        shadowSpherePdesc.cull_mode = SG_CULLMODE_BACK;
        shadowSpherePdesc.face_winding = SG_FACEWINDING_CCW;
        shadowSpherePdesc.sample_count = 1;
        shadowSpherePdesc.label = "shadow_sphere_pipeline";
        s_gfx.shadowSpherePipeline = sg_make_pipeline(in shadowSpherePdesc);

        // Shadow caster pipeline: capsules, see the sphere caster above. The
        // OBB comes from the same cube buffers.
#if WEB || __ANDROID__
        s_gfx.shadowCapsuleShader = sg_make_shader(ShadowCapsuleWebSh.shadow_capsule_caster_shader_desc(sg_query_backend()));
#else
        s_gfx.shadowCapsuleShader = sg_make_shader(shadow_capsule_caster_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc shadowCapsulePdesc = default;
        shadowCapsulePdesc.shader = s_gfx.shadowCapsuleShader;
        shadowCapsulePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        shadowCapsulePdesc.layout.attrs[ATTR_shadow_capsule_caster_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        shadowCapsulePdesc.layout.attrs[ATTR_shadow_capsule_caster_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref shadowCapsulePdesc, INSTANCE_SLOT, sizeof(capsule_instance_t), ShadowCapsuleWebSh.ATTR_shadow_capsule_caster_inst_xform_row0, 6);
#endif
        shadowCapsulePdesc.index_type = SG_INDEXTYPE_UINT16;
        shadowCapsulePdesc.colors[0].pixel_format = SG_PIXELFORMAT_NONE;
        shadowCapsulePdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        shadowCapsulePdesc.depth.compare = SG_COMPAREFUNC_LESS;
        shadowCapsulePdesc.depth.write_enabled = true;
        shadowCapsulePdesc.cull_mode = SG_CULLMODE_BACK;
        shadowCapsulePdesc.face_winding = SG_FACEWINDING_CCW;
        shadowCapsulePdesc.sample_count = 1;
        shadowCapsulePdesc.label = "shadow_capsule_pipeline";
        s_gfx.shadowCapsulePipeline = sg_make_pipeline(in shadowCapsulePdesc);

        // Depth-only pre-pass pipelines
        // Renders all opaque shapes from the main camera into a depth target
        // (rasterizer / early-Z) and an R32F color target carrying positive
        // linear view-space depth. The GTAO compute pipeline reconstructs
        // normals from depth derivatives, so no normal channel is produced
        // here. Sphere/capsule pipelines reuse the lit impostor pattern. Cubes
        // and mesh use the standard raster path.

#if WEB || __ANDROID__
        s_gfx.depthOnlyCubeShader = sg_make_shader(DepthOnlyCubeWebSh.depth_only_cube_prog_shader_desc(sg_query_backend()));
#else
        s_gfx.depthOnlyCubeShader = sg_make_shader(depth_only_cube_prog_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc dnCubePdesc = default;
        dnCubePdesc.shader = s_gfx.depthOnlyCubeShader;
        dnCubePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        dnCubePdesc.layout.attrs[ATTR_depth_only_cube_prog_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        dnCubePdesc.layout.attrs[ATTR_depth_only_cube_prog_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref dnCubePdesc, INSTANCE_SLOT, sizeof(cube_instance_t), DepthOnlyCubeWebSh.ATTR_depth_only_cube_prog_inst_xform_row0, 5);
#endif
        dnCubePdesc.index_type = SG_INDEXTYPE_UINT16;
        dnCubePdesc.colors[0].pixel_format = SG_PIXELFORMAT_R32F;
        dnCubePdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        dnCubePdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        dnCubePdesc.depth.write_enabled = true;
        dnCubePdesc.cull_mode = SG_CULLMODE_BACK;
        dnCubePdesc.face_winding = SG_FACEWINDING_CCW;
        dnCubePdesc.sample_count = 1;
        dnCubePdesc.label = "depth_only_cube_pipeline";
        s_gfx.depthOnlyCubePipeline = sg_make_pipeline(in dnCubePdesc);

#if WEB || __ANDROID__
        s_gfx.depthOnlySphereShader = sg_make_shader(DepthOnlySphereWebSh.depth_only_sphere_prog_shader_desc(sg_query_backend()));
#else
        s_gfx.depthOnlySphereShader = sg_make_shader(depth_only_sphere_prog_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc dnSpherePdesc = default;
        dnSpherePdesc.shader = s_gfx.depthOnlySphereShader;
        dnSpherePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        dnSpherePdesc.layout.attrs[ATTR_depth_only_sphere_prog_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        dnSpherePdesc.layout.attrs[ATTR_depth_only_sphere_prog_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref dnSpherePdesc, INSTANCE_SLOT, sizeof(sphere_instance_t), DepthOnlySphereWebSh.ATTR_depth_only_sphere_prog_inst_xform_row0, 6);
#endif
        dnSpherePdesc.index_type = SG_INDEXTYPE_UINT16;
        dnSpherePdesc.colors[0].pixel_format = SG_PIXELFORMAT_R32F;
        dnSpherePdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        dnSpherePdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        dnSpherePdesc.depth.write_enabled = true;

        // Impostor: bounding-cube proxy with front-face cull (same as lit
        // sphere). Ensures the impostor draws even when the camera is inside
        // the proxy AABB but outside the analytic sphere.
        dnSpherePdesc.cull_mode = SG_CULLMODE_FRONT;
        dnSpherePdesc.face_winding = SG_FACEWINDING_CCW;
        dnSpherePdesc.sample_count = 1;
        dnSpherePdesc.label = "depth_only_sphere_pipeline";
        s_gfx.depthOnlySpherePipeline = sg_make_pipeline(in dnSpherePdesc);

#if WEB || __ANDROID__
        s_gfx.depthOnlyCapsuleShader = sg_make_shader(DepthOnlyCapsuleWebSh.depth_only_capsule_prog_shader_desc(sg_query_backend()));
#else
        s_gfx.depthOnlyCapsuleShader = sg_make_shader(depth_only_capsule_prog_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc dnCapsulePdesc = default;
        dnCapsulePdesc.shader = s_gfx.depthOnlyCapsuleShader;
        dnCapsulePdesc.layout.buffers[0].stride = sizeof(float) * 3;
        dnCapsulePdesc.layout.attrs[ATTR_depth_only_capsule_prog_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        dnCapsulePdesc.layout.attrs[ATTR_depth_only_capsule_prog_in_pos].buffer_index = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref dnCapsulePdesc, INSTANCE_SLOT, sizeof(capsule_instance_t), DepthOnlyCapsuleWebSh.ATTR_depth_only_capsule_prog_inst_xform_row0, 6);
#endif
        dnCapsulePdesc.index_type = SG_INDEXTYPE_UINT16;
        dnCapsulePdesc.colors[0].pixel_format = SG_PIXELFORMAT_R32F;
        dnCapsulePdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        dnCapsulePdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        dnCapsulePdesc.depth.write_enabled = true;
        dnCapsulePdesc.cull_mode = SG_CULLMODE_FRONT;
        dnCapsulePdesc.face_winding = SG_FACEWINDING_CCW;
        dnCapsulePdesc.sample_count = 1;
        dnCapsulePdesc.label = "depth_only_capsule_pipeline";
        s_gfx.depthOnlyCapsulePipeline = sg_make_pipeline(in dnCapsulePdesc);

#if WEB || __ANDROID__
        s_gfx.depthOnlyGeomShader = sg_make_shader(DepthOnlyGeomWebSh.depth_only_geom_prog_shader_desc(sg_query_backend()));
#else
        s_gfx.depthOnlyGeomShader = sg_make_shader(depth_only_geom_prog_shader_desc(sg_query_backend()));
#endif

        sg_pipeline_desc dnGeomPdesc = default;
        dnGeomPdesc.shader = s_gfx.depthOnlyGeomShader;
        dnGeomPdesc.layout.buffers[0].stride = sizeof(float) * 6;
        dnGeomPdesc.layout.attrs[ATTR_depth_only_geom_prog_in_pos].format = SG_VERTEXFORMAT_FLOAT3;
        dnGeomPdesc.layout.attrs[ATTR_depth_only_geom_prog_in_pos].buffer_index = 0;
        dnGeomPdesc.layout.attrs[ATTR_depth_only_geom_prog_in_pos].offset = 0;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref dnGeomPdesc, INSTANCE_SLOT, sizeof(geom_instance_t), DepthOnlyGeomWebSh.ATTR_depth_only_geom_prog_inst_xform_row0, 6);
#endif
        // in_normal is declared by the lit geom vbo at offset 12 but unused here,
        // the shader doesn't declare it so the binding is skipped to match.
        dnGeomPdesc.index_type = SG_INDEXTYPE_UINT32;
        dnGeomPdesc.colors[0].pixel_format = SG_PIXELFORMAT_R32F;
        dnGeomPdesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        dnGeomPdesc.depth.compare = SG_COMPAREFUNC_GREATER;
        dnGeomPdesc.depth.write_enabled = true;
        dnGeomPdesc.cull_mode = SG_CULLMODE_BACK; // match geom pipeline, mirror runs use the front-cull sibling
        dnGeomPdesc.face_winding = SG_FACEWINDING_CCW;
        dnGeomPdesc.sample_count = 1;
        dnGeomPdesc.label = "depth_only_geom_pipeline";
        s_gfx.depthOnlyGeomPipeline = sg_make_pipeline(in dnGeomPdesc);

        sg_pipeline_desc dnGeomMirrorPdesc = dnGeomPdesc;
        dnGeomMirrorPdesc.cull_mode = SG_CULLMODE_FRONT;
        dnGeomMirrorPdesc.label = "depth_only_geom_pipeline_mirror";
        s_gfx.depthOnlyGeomPipelineMirror = sg_make_pipeline(in dnGeomMirrorPdesc);

        // transparent pipelines + per-shape transparent buffers
        // Same shaders as the opaque variants (cubeShader, sphereShader,
        // capsuleShader, geomShader), only the pipeline state differs:
        // * sample_count = 1 (single-sample resolved scene target)
        // * depth.compare = GREATER, depth.write_enabled = false
        // * depth.pixel_format = SG_PIXELFORMAT_DEPTH to match the GTAO
        // prepass attachment (not env->defaults.depth_format, the
        // transparent pass re-attaches the prepass depth, not the MSAA
        // scene depth, so the format must match the prepass image).
        // * premultiplied-alpha blend (ONE / ONE_MINUS_SRC_ALPHA, ADD, RGB+A)
        // matching's overlay convention.
        {
#if WEB || __ANDROID__
            s_gfx.cubeInstBufXp = MakeInstanceBuffer((nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(cube_instance_t), "cube_instances_xp");
            s_gfx.sphereInstBufXp = MakeInstanceBuffer((nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(sphere_instance_t), "sphere_instances_xp");
            s_gfx.capsuleInstBufXp = MakeInstanceBuffer((nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(capsule_instance_t), "capsule_instances_xp");
#else
            sg_buffer_desc cb = default;
            cb.usage.storage_buffer = true;
            cb.usage.stream_update = true;
            cb.size = (nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(cube_instance_t);
            cb.label = "cube_instances_xp";
            s_gfx.cubeInstBufXp = sg_make_buffer(in cb);
            sg_view_desc cv = default;
            cv.storage_buffer.buffer = s_gfx.cubeInstBufXp;
            cv.label = "cube_instances_xp_view";
            s_gfx.cubeInstViewXp = sg_make_view(in cv);

            sg_buffer_desc sb = default;
            sb.usage.storage_buffer = true;
            sb.usage.stream_update = true;
            sb.size = (nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(sphere_instance_t);
            sb.label = "sphere_instances_xp";
            s_gfx.sphereInstBufXp = sg_make_buffer(in sb);
            sg_view_desc sv = default;
            sv.storage_buffer.buffer = s_gfx.sphereInstBufXp;
            sv.label = "sphere_instances_xp_view";
            s_gfx.sphereInstViewXp = sg_make_view(in sv);

            sg_buffer_desc kb = default;
            kb.usage.storage_buffer = true;
            kb.usage.stream_update = true;
            kb.size = (nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(capsule_instance_t);
            kb.label = "capsule_instances_xp";
            s_gfx.capsuleInstBufXp = sg_make_buffer(in kb);
            sg_view_desc kv = default;
            kv.storage_buffer.buffer = s_gfx.capsuleInstBufXp;
            kv.label = "capsule_instances_xp_view";
            s_gfx.capsuleInstViewXp = sg_make_view(in kv);
#endif
        }

        // The transparent pipelines share their shader with the opaque sibling
        // and differ only in blend/depth/sample/depth-format. Build a desc by
        // copying the opaque one and patching the differing fields.
        sg_pipeline_desc cubeXpDesc = cubePdesc;
        cubeXpDesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        cubeXpDesc.depth.compare = SG_COMPAREFUNC_GREATER;
        cubeXpDesc.depth.write_enabled = false;
        cubeXpDesc.sample_count = 1;
        cubeXpDesc.colors[0].blend.enabled = true;
        cubeXpDesc.colors[0].blend.src_factor_rgb = SG_BLENDFACTOR_ONE;
        cubeXpDesc.colors[0].blend.dst_factor_rgb = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        cubeXpDesc.colors[0].blend.op_rgb = SG_BLENDOP_ADD;
        cubeXpDesc.colors[0].blend.src_factor_alpha = SG_BLENDFACTOR_ONE;
        cubeXpDesc.colors[0].blend.dst_factor_alpha = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        cubeXpDesc.colors[0].blend.op_alpha = SG_BLENDOP_ADD;
        cubeXpDesc.label = "cube_pipeline_xp";
        s_gfx.cubePipelineXp = sg_make_pipeline(in cubeXpDesc);

        sg_pipeline_desc sphereXpDesc = spherePdesc;
        sphereXpDesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        sphereXpDesc.depth.compare = SG_COMPAREFUNC_GREATER;
        sphereXpDesc.depth.write_enabled = false;
        sphereXpDesc.sample_count = 1;
        sphereXpDesc.alpha_to_coverage_enabled = false;
        sphereXpDesc.colors[0].blend = cubeXpDesc.colors[0].blend;
        sphereXpDesc.label = "sphere_pipeline_xp";
        s_gfx.spherePipelineXp = sg_make_pipeline(in sphereXpDesc);

        sg_pipeline_desc capsuleXpDesc = capsulePdesc;
        capsuleXpDesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        capsuleXpDesc.depth.compare = SG_COMPAREFUNC_GREATER;
        capsuleXpDesc.depth.write_enabled = false;
        capsuleXpDesc.sample_count = 1;
        capsuleXpDesc.alpha_to_coverage_enabled = false;
        capsuleXpDesc.colors[0].blend = cubeXpDesc.colors[0].blend;
        capsuleXpDesc.label = "capsule_pipeline_xp";
        s_gfx.capsulePipelineXp = sg_make_pipeline(in capsuleXpDesc);

        sg_pipeline_desc geomXpDesc = geomPdesc;
        geomXpDesc.depth.pixel_format = SG_PIXELFORMAT_DEPTH;
        geomXpDesc.depth.compare = SG_COMPAREFUNC_GREATER;
        geomXpDesc.depth.write_enabled = false;
        // Only hulls are drawn transparent and they never have negative scale
        geomXpDesc.cull_mode = SG_CULLMODE_BACK;
        geomXpDesc.sample_count = 1;
        geomXpDesc.colors[0].blend = cubeXpDesc.colors[0].blend;
        geomXpDesc.label = "geom_pipeline_xp";
        s_gfx.geomPipelineXp = sg_make_pipeline(in geomXpDesc);

        if (ArenaInit(ref s_gfx.cubeArena, (nuint)SHAPE_CAPACITY * (nuint)sizeof(cube_instance_t)) != 0)
        {
            SLog.Error("[gfx/error] cube arena alloc failed", "box3d");
            s_gfx.errorCount++;
        }
        if (ArenaInit(ref s_gfx.sphereArena, (nuint)SHAPE_CAPACITY * (nuint)sizeof(sphere_instance_t)) != 0)
        {
            SLog.Error("[gfx/error] sphere arena alloc failed", "box3d");
            s_gfx.errorCount++;
        }
        if (ArenaInit(ref s_gfx.capsuleArena, (nuint)SHAPE_CAPACITY * (nuint)sizeof(capsule_instance_t)) != 0)
        {
            SLog.Error("[gfx/error] capsule arena alloc failed", "box3d");
            s_gfx.errorCount++;
        }
        if (ArenaInit(ref s_gfx.cubeArenaXp, (nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(cube_instance_t)) != 0)
        {
            SLog.Error("[gfx/error] cube(xp) arena alloc failed", "box3d");
            s_gfx.errorCount++;
        }
        if (ArenaInit(ref s_gfx.sphereArenaXp, (nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(sphere_instance_t)) != 0)
        {
            SLog.Error("[gfx/error] sphere(xp) arena alloc failed", "box3d");
            s_gfx.errorCount++;
        }
        if (ArenaInit(ref s_gfx.capsuleArenaXp, (nuint)TRANSPARENT_SHAPE_CAPACITY * (nuint)sizeof(capsule_instance_t)) != 0)
        {
            SLog.Error("[gfx/error] capsule(xp) arena alloc failed", "box3d");
            s_gfx.errorCount++;
        }

        // C _Static_assert: the lit shaders carry their own SHADOW_CASCADE_COUNT, and nothing links it
        // to the one here. C# cannot take sizeof of a struct in a constant, so check at startup instead.
        // Tripping this means regenerating the shaders.
        CheckCascadeCount(sizeof(ub_pass_t.cascade_matricesCollection), "cube");
        CheckCascadeCount(sizeof(sphere_ub_pass_t.cascade_matricesCollection), "sphere");
        CheckCascadeCount(sizeof(capsule_ub_pass_t.cascade_matricesCollection), "capsule");
        CheckCascadeCount(sizeof(geom_ub_pass_t.cascade_matricesCollection), "geom");

        // procedural sky pipeline (drawn after opaque in DrawScene).
        InitSky(in env);

        // IBL: BRDF LUT generated immediately at boot, sky cubemap +
        // SH coefficients are filled on the first DrawScene via the dirty
        // flag picked up by RebuildImageBasedLightingIfDirty.
        InitImageBasedLighting(in env);

        // GTAO: owns the depth pre-pass target plus the AO trace targets.
        // Sized lazily per frame via ResizeGTAO from the main render
        // entry points.
        InitAmbientOcclusion();

        // HDR scene target (RGBA16F MSAA + resolve), the opaque-scene pass
        // writes here, the tonemap pass samples the resolved copy and writes
        // the swapchain/test output.
        InitSceneTarget(in env);
        InitToneMap();
        InitEdges();
        InitHighlightTarget();
        HighlightMaskInit();
        InitHighlightOutline();
        OverlayInit();
        WorldTextInit();
        s_gfx.swapchainColorFormat = env.defaults.color_format;

        s_gfx.sun.dirToSun = b3Normalize(V3(0.5f, 0.8f, 0.4f));

        // Sun strength 8.0 matches the target "soft" sun:sky luminance ratio
        // (~8:1) under AgX with EV=-2. AgX's curve absorbs the extra headroom
        // and the image lands at a sensible exposure.
        // Using s to reduce the sun strength
        s_gfx.sun.color = V3(8.0f, 7.6f, 6.8f);

        // Multiplies the color to make the strength easily tuned
        s_gfx.sun.strength = 0.8f;

        // Ambient 0.10 keeps the ~10:1 sun:sky luminance ratio under the PBR
        // ambient term (added flat as base_color * ambient).
        s_gfx.sun.ambient = 0.10f;

        // Default exposure: Preetham at physical strength is bright, -2 EV
        // brings the integrated sky+sun into AgX's sweet spot.
        s_gfx.exposureEv = -2.5f;

        // 1.0 is AgX's stock Standard look (identity), the Render Settings
        // panel raises it to counteract AgX's path-to-white desaturation.
        s_gfx.tonemapSaturation = 1.4f;

        // IBL on by default, the Render Settings panel toggles it.
        s_gfx.iblEnabled = true;

        // Spec turbidity.
        s_gfx.turbidity = 2.2f;

        // edge overlay: off by default, SetEdgeOverlayParams flips it on.
        s_gfx.edgeOverlay = GetDefaultEdgeParams();

        // highlight outline: enabled by default but the mask is empty until
        // the adapter forwards hovered/selected shapes, so nothing draws unless
        // the host wires up picking.
        s_gfx.highlight = GetDefaultHighlightParams();

        // Bring IBL in sync with the initial sun before the first frame so
        // lit pipelines (once they sample the cubemap) don't read garbage
        // upper mips on frame 0. Bakes y-up, the first frame's up axis arrives
        // via FrameInput and rebakes if it differs.
        RebuildImageBasedLightingIfDirty(s_gfx.sun.dirToSun, s_gfx.turbidity, false);
    }

    private static void CheckCascadeCount(int cascadeBytes, string shaderName)
    {
        if (cascadeBytes / sizeof(Mat4) != SHADOW_CASCADE_COUNT)
        {
            SLog.Error(CFormat.Format("[gfx/error] %s shader cascade count differs from SHADOW_CASCADE_COUNT", shaderName), "box3d");
            s_gfx.errorCount++;
        }
    }

    // Sun settings
    public static void SetSun(Sun sun)
    {
        float lenSq = sun.dirToSun.x * sun.dirToSun.x + sun.dirToSun.y * sun.dirToSun.y + sun.dirToSun.z * sun.dirToSun.z;
        if (lenSq > 0.0f)
        {
            sun.dirToSun = b3Normalize(sun.dirToSun);
        }
        else
        {
            sun.dirToSun = b3Vec3_axisY;
        }
        s_gfx.sun = sun;
        s_gfx.sun.strength = b3ClampFloat(s_gfx.sun.strength, 0.0f, 1.0f);

        SetShadowSunDir(sun.dirToSun);
        // The sun direction is a single source of truth, every consumer
        // (shadow caster, direct lighting, sky, IBL) reads it through the
        // renderer. Marking IBL dirty here ensures the cubemap + SH stay in
        // step on the next DrawScene without callers having to remember.
        MarkIblDirty();
    }

    private static b3Vec3 TransformDir(Mat4 m, b3Vec3 v)
    {
        // 3x3 of m times v (treats v as a direction, ignores translation).
        Vec4 r = MulMV4(m, MakeVec4(v.x, v.y, v.z, 0.0f));
        return V3(r.x, r.y, r.z);
    }

    // One vec4 lane per cascade, which is what caps the count at four. Lanes past
    // the count stay zero, so a shader built for more would read unlit rather than
    // garbage.
    private static Vec4 PackCascades(delegate*<int, float> get)
    {
        float* lanes = stackalloc float[4] { 0.0f, 0.0f, 0.0f, 0.0f };
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
        {
            lanes[i] = get(i);
        }
        return MakeVec4(lanes[0], lanes[1], lanes[2], lanes[3]);
    }

    private static sg_pass_action MakeSceneClear()
    {
        sg_pass_action a = default;
        a.colors[0].load_action = SG_LOADACTION_CLEAR;
        a.colors[0].clear_value = new sg_color { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f };
        a.depth.load_action = SG_LOADACTION_CLEAR;
        a.depth.clear_value = 0.0f; // reverse-Z far
        return a;
    }

    // Every storage-buffer upload of the shape streams lives here (GLES3/WebGL2 have no storage
    // buffers, a vertex-buffer-instancing path would replace this one function plus the bindings).
    private static void UploadInstances()
    {
        if (s_gfx.cubeCount > 0)
        {
            sg_range r;
            r.ptr = s_gfx.cubeBase;
            r.size = s_gfx.cubeCount * (nuint)sizeof(cube_instance_t);
            sg_update_buffer(s_gfx.cubeInstBuf, in r);
        }
        if (s_gfx.sphereCount > 0)
        {
            sg_range r;
            r.ptr = s_gfx.sphereBase;
            r.size = s_gfx.sphereCount * (nuint)sizeof(sphere_instance_t);
            sg_update_buffer(s_gfx.sphereInstBuf, in r);
        }
        if (s_gfx.capsuleCount > 0)
        {
            sg_range r;
            r.ptr = s_gfx.capsuleBase;
            r.size = s_gfx.capsuleCount * (nuint)sizeof(capsule_instance_t);
            sg_update_buffer(s_gfx.capsuleInstBuf, in r);
        }
        // same shape arena upload pattern for the transparent buffers.
        // Per-instance picks happen at draw time via ub_draw.inst_base, so the
        // buffers can stay in append-order (no need to permute by view-Z here).
        if (s_gfx.cubeCountXp > 0)
        {
            sg_range r;
            r.ptr = s_gfx.cubeBaseXp;
            r.size = s_gfx.cubeCountXp * (nuint)sizeof(cube_instance_t);
            sg_update_buffer(s_gfx.cubeInstBufXp, in r);
        }
        if (s_gfx.sphereCountXp > 0)
        {
            sg_range r;
            r.ptr = s_gfx.sphereBaseXp;
            r.size = s_gfx.sphereCountXp * (nuint)sizeof(sphere_instance_t);
            sg_update_buffer(s_gfx.sphereInstBufXp, in r);
        }
        if (s_gfx.capsuleCountXp > 0)
        {
            sg_range r;
            r.ptr = s_gfx.capsuleBaseXp;
            r.size = s_gfx.capsuleCountXp * (nuint)sizeof(capsule_instance_t);
            sg_update_buffer(s_gfx.capsuleInstBufXp, in r);
        }
        UploadMeshInstances();
    }

    // Render every caster shape into the cascade i shadow map. Each cascade
    // gets one pass, depth attachment is the per-cascade view, viewport is
    // the full shadow texture. The pass is always begun (even with zero
    // casters) so the attachment gets cleared and lit shaders won't read
    // stale data.
    private static void DrawShadowCascade(int cascade)
    {
        sg_push_debug_group(s_cascadeMarkers[cascade]);
        BeginShadowPass(cascade);

        Mat4 lightVP = GetCascadeMatrix(cascade);
        bool viewportApplied = false;

        // Impostor casters march along the light from the proxy face they
        // rasterized, then turn the hit into clip depth themselves. Both
        // quantities come out of the projection's depth row, which under an
        // orthographic light varies only along the light axis: its gradient
        // is the direction light travels, and it is the row that maps a
        // world position to depth. Reading the direction back off the matrix
        // rather than off the sun keeps the two from drifting apart.
        Vec4 lightDepthRow = MakeVec4(lightVP.cx.z, lightVP.cy.z, lightVP.cz.z, lightVP.cw.z);
        b3Vec3 lightDir = b3Normalize(V3(lightDepthRow.x, lightDepthRow.y, lightDepthRow.z));
        Vec4 lightDirPacked = MakeVec4(lightDir.x, lightDir.y, lightDir.z, 0.0f);

        // Cubes
        if (s_gfx.cubeCount > 0)
        {
            sg_push_debug_group("caster_cube");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }
            sg_apply_pipeline(s_gfx.shadowCubePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.cubeInstBuf;
#else
            bindings.views[VIEW_shadow_cube_cube_instances] = s_gfx.cubeInstView;
#endif
            sg_apply_bindings(in bindings);

            shadow_cube_ub_frame_t ub = default;
            ub.light_view_proj = lightVP;
            sg_apply_uniforms(UB_shadow_cube_ub_frame, RangeOf(&ub));
            shadow_cube_ub_draw_t udraw = default;
            sg_apply_uniforms(UB_shadow_cube_ub_draw, RangeOf(&udraw));

            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.cubeCount);
            sg_pop_debug_group();
        }

        // Spheres
        if (s_gfx.sphereCount > 0)
        {
            sg_push_debug_group("caster_sphere");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }
            sg_apply_pipeline(s_gfx.shadowSpherePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.sphereInstBuf;
#else
            bindings.views[VIEW_shadow_sphere_instances] = s_gfx.sphereInstView;
#endif
            sg_apply_bindings(in bindings);

            shadow_sphere_ub_frame_t sub = default;
            sub.light_view_proj = lightVP;
            sg_apply_uniforms(UB_shadow_sphere_ub_frame, RangeOf(&sub));
            shadow_sphere_ub_pass_t supass = default;
            supass.light_dir = lightDirPacked;
            supass.depth_row = lightDepthRow;
            sg_apply_uniforms(UB_shadow_sphere_ub_pass, RangeOf(&supass));
            shadow_sphere_ub_draw_t sudraw = default;
            sg_apply_uniforms(UB_shadow_sphere_ub_draw, RangeOf(&sudraw));

            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.sphereCount);
            sg_pop_debug_group();
        }

        // Capsules
        if (s_gfx.capsuleCount > 0)
        {
            sg_push_debug_group("caster_capsule");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }
            sg_apply_pipeline(s_gfx.shadowCapsulePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.capsuleInstBuf;
#else
            bindings.views[VIEW_shadow_capsule_instances] = s_gfx.capsuleInstView;
#endif
            sg_apply_bindings(in bindings);

            shadow_capsule_ub_frame_t cub = default;
            cub.light_view_proj = lightVP;
            sg_apply_uniforms(UB_shadow_capsule_ub_frame, RangeOf(&cub));
            shadow_capsule_ub_pass_t cupass = default;
            cupass.light_dir = lightDirPacked;
            cupass.depth_row = lightDepthRow;
            sg_apply_uniforms(UB_shadow_capsule_ub_pass, RangeOf(&cupass));
            shadow_capsule_ub_draw_t cudraw = default;
            sg_apply_uniforms(UB_shadow_capsule_ub_draw, RangeOf(&cudraw));

            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.capsuleCount);
            sg_pop_debug_group();
        }

        // Triangle geometries (hulls, meshes, heightfields)
        // One draw per registry entry, same per-entry bindings as the lit
        // pipeline, just a different (depth-only) shader and ub_frame.
        int geomSpanCount = GetMeshDrawSpanCount();
        int geomMirrorSpanCount = GetMeshMirrorDrawSpanCount();
        if (geomSpanCount > 0 || geomMirrorSpanCount > 0)
        {
            sg_push_debug_group("caster_geom");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }

            shadow_geom_ub_frame_t gub = default;
            gub.light_view_proj = lightVP;

            sg_view geomInstView = GetMeshInstanceView();
            for (int pass = 0; pass < 2; ++pass)
            {
                int spanCount = (pass == 0) ? geomSpanCount : geomMirrorSpanCount;
                if (spanCount == 0)
                {
                    continue;
                }
                sg_apply_pipeline((pass == 0) ? s_gfx.shadowGeomPipeline : s_gfx.shadowGeomPipelineMirror);
                sg_apply_uniforms(UB_shadow_geom_ub_frame, RangeOf(&gub));

                for (int i = 0; i < spanCount; ++i)
                {
                    MeshDrawSpan span = (pass == 0) ? GetMeshDrawSpan(i) : GetMeshMirrorDrawSpan(i);

                    sg_bindings bindings = default;
                    bindings.vertex_buffers[0] = span.vbo;
                    bindings.index_buffer = span.ibo;
#if WEB || __ANDROID__
                    bindings.vertex_buffers[INSTANCE_SLOT] = GetMeshInstanceBuffer();
                    bindings.vertex_buffer_offsets[INSTANCE_SLOT] = span.firstInstance * sizeof(geom_instance_t);
#else
                    bindings.views[VIEW_shadow_geom_instances] = geomInstView;
#endif
                    sg_apply_bindings(in bindings);

                    shadow_geom_ub_draw_t gud = default;
                    gud.inst_base[0] = span.firstInstance;
                    sg_apply_uniforms(UB_shadow_geom_ub_draw, RangeOf(&gud));

                    sg_draw(0, (uint)span.indexCount, (uint)span.instanceCount);
                }
            }
            sg_pop_debug_group();
        }

        // Transparent shadow casters
        // Per-instance per-shape: emit a 1-instance shadow draw for each
        // transparent shape with material.z packed as SHADOW_FULL. SHADOW_NONE
        // entries are skipped here, so the cascade depth map ignores them.
        // Opaque casters above are batched, transparent counts are small
        // enough that per-instance draws are fine.
        if (s_gfx.cubeCountXp > 0)
        {
            sg_push_debug_group("caster_cube_xp");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }
            sg_apply_pipeline(s_gfx.shadowCubePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.cubeInstBufXp;
#else
            bindings.views[VIEW_shadow_cube_cube_instances] = s_gfx.cubeInstViewXp;
#endif
            sg_apply_bindings(in bindings);

            shadow_cube_ub_frame_t ub = default;
            ub.light_view_proj = lightVP;
            sg_apply_uniforms(UB_shadow_cube_ub_frame, RangeOf(&ub));

            for (nuint i = 0; i < s_gfx.cubeCountXp; ++i)
            {
                if (s_gfx.cubeBaseXp[i].material.z < 0.5f)
                    continue; // SHADOW_NONE
                shadow_cube_ub_draw_t udraw = default;
                udraw.inst_base[0] = (int)i;
#if WEB || __ANDROID__
                bindings.vertex_buffer_offsets[INSTANCE_SLOT] = (int)i * sizeof(cube_instance_t);
                sg_apply_bindings(in bindings);
#endif
                sg_apply_uniforms(UB_shadow_cube_ub_draw, RangeOf(&udraw));
                sg_draw(0, CUBE_INDEX_COUNT, 1);
            }
            sg_pop_debug_group();
        }

        if (s_gfx.sphereCountXp > 0)
        {
            sg_push_debug_group("caster_sphere_xp");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }
            sg_apply_pipeline(s_gfx.shadowSpherePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.sphereInstBufXp;
#else
            bindings.views[VIEW_shadow_sphere_instances] = s_gfx.sphereInstViewXp;
#endif
            sg_apply_bindings(in bindings);

            shadow_sphere_ub_frame_t sub = default;
            sub.light_view_proj = lightVP;
            sg_apply_uniforms(UB_shadow_sphere_ub_frame, RangeOf(&sub));
            shadow_sphere_ub_pass_t supass = default;
            supass.light_dir = lightDirPacked;
            supass.depth_row = lightDepthRow;
            sg_apply_uniforms(UB_shadow_sphere_ub_pass, RangeOf(&supass));

            for (nuint i = 0; i < s_gfx.sphereCountXp; ++i)
            {
                if (s_gfx.sphereBaseXp[i].material.z < 0.5f)
                    continue;
                shadow_sphere_ub_draw_t sudraw = default;
                sudraw.inst_base[0] = (int)i;
#if WEB || __ANDROID__
                bindings.vertex_buffer_offsets[INSTANCE_SLOT] = (int)i * sizeof(sphere_instance_t);
                sg_apply_bindings(in bindings);
#endif
                sg_apply_uniforms(UB_shadow_sphere_ub_draw, RangeOf(&sudraw));
                sg_draw(0, CUBE_INDEX_COUNT, 1);
            }
            sg_pop_debug_group();
        }

        if (s_gfx.capsuleCountXp > 0)
        {
            sg_push_debug_group("caster_capsule_xp");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }
            sg_apply_pipeline(s_gfx.shadowCapsulePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.capsuleInstBufXp;
#else
            bindings.views[VIEW_shadow_capsule_instances] = s_gfx.capsuleInstViewXp;
#endif
            sg_apply_bindings(in bindings);

            shadow_capsule_ub_frame_t cub = default;
            cub.light_view_proj = lightVP;
            sg_apply_uniforms(UB_shadow_capsule_ub_frame, RangeOf(&cub));
            shadow_capsule_ub_pass_t cupass = default;
            cupass.light_dir = lightDirPacked;
            cupass.depth_row = lightDepthRow;
            sg_apply_uniforms(UB_shadow_capsule_ub_pass, RangeOf(&cupass));

            for (nuint i = 0; i < s_gfx.capsuleCountXp; ++i)
            {
                if (s_gfx.capsuleBaseXp[i].material.z < 0.5f)
                    continue;
                shadow_capsule_ub_draw_t cudraw = default;
                cudraw.inst_base[0] = (int)i;
#if WEB || __ANDROID__
                bindings.vertex_buffer_offsets[INSTANCE_SLOT] = (int)i * sizeof(capsule_instance_t);
                sg_apply_bindings(in bindings);
#endif
                sg_apply_uniforms(UB_shadow_capsule_ub_draw, RangeOf(&cudraw));
                sg_draw(0, CUBE_INDEX_COUNT, 1);
            }
            sg_pop_debug_group();
        }

        int geomXpCount = GetTransparentMeshInstanceCount();
        if (geomXpCount > 0)
        {
            sg_push_debug_group("caster_geom_xp");
            if (!viewportApplied)
            {
                sg_apply_viewport(0, 0, SHADOW_RESOLUTION, SHADOW_RESOLUTION, true);
                viewportApplied = true;
            }
            sg_apply_pipeline(s_gfx.shadowGeomPipeline);

            shadow_geom_ub_frame_t gub = default;
            gub.light_view_proj = lightVP;
            sg_apply_uniforms(UB_shadow_geom_ub_frame, RangeOf(&gub));

            sg_view xpInstView = GetTransparentMeshInstanceView();
            sg_buffer currentVbo = default;
            sg_buffer currentIbo = default;
            for (int i = 0; i < geomXpCount; ++i)
            {
                MeshXpInstance xp = GetTransparentMeshInstance(i);
                if (xp.shadowCast < 0.5f)
                    continue;
#if WEB || __ANDROID__
                if (true) // the instance offset changes every draw
#else
                if (xp.vbo.id != currentVbo.id || xp.ibo.id != currentIbo.id)
#endif
                {
                    sg_bindings bindings = default;
                    bindings.vertex_buffers[0] = xp.vbo;
                    bindings.index_buffer = xp.ibo;
#if WEB || __ANDROID__
                    bindings.vertex_buffers[INSTANCE_SLOT] = GetTransparentMeshInstanceBuffer();
                    bindings.vertex_buffer_offsets[INSTANCE_SLOT] = xp.firstInstance * sizeof(geom_instance_t);
#else
                    bindings.views[VIEW_shadow_geom_instances] = xpInstView;
#endif
                    sg_apply_bindings(in bindings);
                    currentVbo = xp.vbo;
                    currentIbo = xp.ibo;
                }
                shadow_geom_ub_draw_t gud = default;
                gud.inst_base[0] = xp.firstInstance;
                sg_apply_uniforms(UB_shadow_geom_ub_draw, RangeOf(&gud));
                sg_draw(0, (uint)xp.indexCount, 1);
            }
            sg_pop_debug_group();
        }

        EndShadowPass();
        sg_pop_debug_group();
    }

    private static void DrawScene(int targetWidth, int targetHeight, in FrameInput frame)
    {
        Mat4 viewProj = MulMM4(frame.proj, frame.view);
        // inv(P*V) = inv(V)*inv(P), produced from the same params as P and V.
        Mat4 invViewProj = MulMM4(frame.viewInv, frame.projInv);

        float w = (float)targetWidth;
        float h = (float)targetHeight;
        Vec4 viewport = MakeVec4(w, h, w > 0.0f ? 1.0f / w : 0.0f, h > 0.0f ? 1.0f / h : 0.0f);

        // Sun direction TO the light. Sphere/capsule/geom shaders work in
        // world space (analytic normals or per-vertex-data normals), the cube
        // shader works in view space (dFdx/dFdy of v_view_pos, converting to
        // world inverts the normal on D3D11). Both forms uploaded so each
        // pipeline takes what it needs.
        b3Vec3 sunWorld = s_gfx.sun.dirToSun;
        b3Vec3 sunView = b3Normalize(TransformDir(frame.view, sunWorld));
        // pre-multiply sun_color RGB by pi so the BRDF's `baseColor / pi`
        // diffuse term cancels out to the old Lambert magnitude. This treats
        // sun.color as illuminance (user-facing convention preserved from
        // ) rather than radiance, keeps existing scenes recognizable
        // through the PBR transition. Ambient (sun_color.a) is unscaled.
        float str = s_gfx.sun.strength * B3_PI;
        Vec4 sunColor = MakeVec4(s_gfx.sun.color.x * str, s_gfx.sun.color.y * str, s_gfx.sun.color.z * str, s_gfx.sun.ambient);

        // Cascade data built once and copied into each lit pipeline's ub_pass.
        // .w packs a backend-conditional UV.y sign for the shadow lookup:
        // OpenGL render targets have V=0 at the bottom (UV.y matches NDC.y so
        // sign = +1), D3D11/Metal/WebGPU put V=0 at the top (sign = -1 to
        // flip). The shader multiplies NDC.y by this before mapping to UV.y.
        sg_backend backend = sg_query_backend();
        float uvYSign = (backend == SG_BACKEND_GLCORE || backend == SG_BACKEND_GLES3) ? 1.0f : -1.0f;
        Vec4 shadowParams = MakeVec4(uvYSign, GetShadowTexelSize(), 0.0f, 0.0f);
        Vec4 cascadeFarViewZ = PackCascades(&GetCascadeFarViewZ);
        Vec4 cascadeTexelWorld = PackCascades(&GetCascadeTexelWorld);
        Vec4 cascadeDepthBias = PackCascades(&GetCascadeDepthBias);
        Mat4* cascadeMatrices = stackalloc Mat4[SHADOW_CASCADE_COUNT];
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
        {
            cascadeMatrices[i] = GetCascadeMatrix(i);
        }
        sg_view shadowSampleView = GetShadowSampleView();
        sg_sampler shadowSampler = GetShadowSampler();

        // IBL state, pulled once, shared across every lit pipeline.
        // sh is stored as b3Vec3 in the IBL cache, the UBO layout expects
        // Vec4 with .w padding (std140 array stride).
        sg_view iblSpecView = GetIblSpecularView();
        sg_sampler iblSpecSampler = GetIblSpecularSampler();
        sg_view iblLutView = GetIblBrdfLutView();
        sg_sampler iblLutSampler = GetIblBrdfLutSampler();
        float iblMaxLod = GetIblSpecularMaxLod();
        // ibl_params.y: 1.0 = IBL ambient, 0.0 = legacy flat ambient. Shared
        // across all four lit pipelines' ub_pass below.
        float iblEnabledFlag = s_gfx.iblEnabled ? 1.0f : 0.0f;
        b3Vec3* iblSh = stackalloc b3Vec3[9];
        GetIblSphericalHarmonicCoefficients(iblSh);

        // GTAO state, full-res R16F `result` AO target sampled per-
        // fragment in every lit pipeline.
        sg_view aoView = GetAOResultSampleView();
        sg_sampler aoSampler = GetAOLinearSampler();

        // Cubes
        if (s_gfx.cubeCount > 0)
        {
            ub_frame_t ub = default;
            ub.view = frame.view;
            ub.proj = frame.proj;
            ub.view_proj = viewProj;
            ub.inv_view_proj = invViewProj;
            ub.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, frame.time);
            ub.viewport = viewport;

            ub_pass_t up = default;
            up.sun_dir_view = MakeVec4(sunView.x, sunView.y, sunView.z, 0.0f);
            up.sun_color = sunColor;
            up.flags[0] = frame.debugMode;
            up.cascade_far_view_z = cascadeFarViewZ;
            up.cascade_texel_world = cascadeTexelWorld;
            up.cascade_depth_bias = cascadeDepthBias;
            up.shadow_params = shadowParams;
            for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
                up.cascade_matrices[i] = cascadeMatrices[i];
            up.view = frame.view;
            up.camera_pos_world = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
            for (int i = 0; i < 9; ++i)
            {
                up.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
            }
            up.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

            sg_apply_pipeline(s_gfx.cubePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.cubeInstBuf;
#else
            bindings.views[VIEW_cube_instances] = s_gfx.cubeInstView;
#endif
            bindings.views[VIEW_tex_shadow] = shadowSampleView;
            bindings.views[VIEW_tex_ibl_spec] = iblSpecView;
            bindings.views[VIEW_tex_brdf_lut] = iblLutView;
            bindings.views[VIEW_tex_ao] = aoView;
            bindings.samplers[SMP_smp_shadow] = shadowSampler;
            bindings.samplers[SMP_smp_ibl_spec] = iblSpecSampler;
            bindings.samplers[SMP_smp_brdf_lut] = iblLutSampler;
            bindings.samplers[SMP_smp_ao] = aoSampler;
            sg_apply_bindings(in bindings);
            sg_apply_uniforms(UB_ub_frame, RangeOf(&ub));
            sg_apply_uniforms(UB_ub_pass, RangeOf(&up));
            // opaque draws bind the contiguous opaque arena, inst_base = 0
            // collapses items[inst_base.x + gl_InstanceIndex] back to plain
            // items[gl_InstanceIndex], bit-identical to the lookup.
            ub_draw_t udraw = default;
            sg_apply_uniforms(UB_ub_draw, RangeOf(&udraw));
            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.cubeCount);
        }

        // Sphere impostors
        if (s_gfx.sphereCount > 0)
        {
            sphere_ub_frame_t sub = default;
            sub.view_proj = viewProj;

            sphere_ub_pass_t sup = default;
            sup.sun_dir_world = MakeVec4(sunWorld.x, sunWorld.y, sunWorld.z, 0.0f);
            sup.sun_color = sunColor;
            sup.flags[0] = frame.debugMode;
            sup.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
            sup.view_proj = viewProj;
            sup.view = frame.view;
            sup.cascade_far_view_z = cascadeFarViewZ;
            sup.cascade_texel_world = cascadeTexelWorld;
            sup.cascade_depth_bias = cascadeDepthBias;
            sup.shadow_params = shadowParams;
            for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
                sup.cascade_matrices[i] = cascadeMatrices[i];
            for (int i = 0; i < 9; ++i)
            {
                sup.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
            }
            sup.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

            sg_apply_pipeline(s_gfx.spherePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.sphereInstBuf;
#else
            bindings.views[VIEW_sphere_instances] = s_gfx.sphereInstView;
#endif
            bindings.views[VIEW_sphere_tex_shadow] = shadowSampleView;
            bindings.views[VIEW_sphere_tex_ibl_spec] = iblSpecView;
            bindings.views[VIEW_sphere_tex_brdf_lut] = iblLutView;
            bindings.views[VIEW_sphere_tex_ao] = aoView;
            bindings.samplers[SMP_sphere_smp_shadow] = shadowSampler;
            bindings.samplers[SMP_sphere_smp_ibl_spec] = iblSpecSampler;
            bindings.samplers[SMP_sphere_smp_brdf_lut] = iblLutSampler;
            bindings.samplers[SMP_sphere_smp_ao] = aoSampler;
            sg_apply_bindings(in bindings);
            sg_apply_uniforms(UB_sphere_ub_frame, RangeOf(&sub));
            sg_apply_uniforms(UB_sphere_ub_pass, RangeOf(&sup));
            sphere_ub_draw_t sudraw = default;
            sg_apply_uniforms(UB_sphere_ub_draw, RangeOf(&sudraw));
            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.sphereCount);
        }

        // Capsule impostors
        if (s_gfx.capsuleCount > 0)
        {
            capsule_ub_frame_t cub = default;
            cub.view_proj = viewProj;

            capsule_ub_pass_t cup = default;
            cup.sun_dir_world = MakeVec4(sunWorld.x, sunWorld.y, sunWorld.z, 0.0f);
            cup.sun_color = sunColor;
            cup.flags[0] = frame.debugMode;
            cup.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
            cup.view_proj = viewProj;
            cup.view = frame.view;
            cup.cascade_far_view_z = cascadeFarViewZ;
            cup.cascade_texel_world = cascadeTexelWorld;
            cup.cascade_depth_bias = cascadeDepthBias;
            cup.shadow_params = shadowParams;
            for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
                cup.cascade_matrices[i] = cascadeMatrices[i];
            for (int i = 0; i < 9; ++i)
            {
                cup.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
            }
            cup.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

            sg_apply_pipeline(s_gfx.capsulePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.capsuleInstBuf;
#else
            bindings.views[VIEW_capsule_instances] = s_gfx.capsuleInstView;
#endif
            bindings.views[VIEW_capsule_tex_shadow] = shadowSampleView;
            bindings.views[VIEW_capsule_tex_ibl_spec] = iblSpecView;
            bindings.views[VIEW_capsule_tex_brdf_lut] = iblLutView;
            bindings.views[VIEW_capsule_tex_ao] = aoView;
            bindings.samplers[SMP_capsule_smp_shadow] = shadowSampler;
            bindings.samplers[SMP_capsule_smp_ibl_spec] = iblSpecSampler;
            bindings.samplers[SMP_capsule_smp_brdf_lut] = iblLutSampler;
            bindings.samplers[SMP_capsule_smp_ao] = aoSampler;
            sg_apply_bindings(in bindings);
            sg_apply_uniforms(UB_capsule_ub_frame, RangeOf(&cub));
            sg_apply_uniforms(UB_capsule_ub_pass, RangeOf(&cup));
            capsule_ub_draw_t cudraw = default;
            sg_apply_uniforms(UB_capsule_ub_draw, RangeOf(&cudraw));
            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.capsuleCount);
        }

        // Triangle geometries (hulls, meshes, heightfields)
        // The registry produced one draw span per geometry that had at least one
        // instance this frame. Each span carries its own vbo+ibo and a base
        // offset into the shared instance buffer. Normal spans back-cull, mirror
        // spans front-cull, drawn in two passes so the pipeline binds at most
        // twice. Uniforms re-apply after each pipeline switch, only the bindings
        // (vbo/ibo) and ub_draw (inst_base) change per span.
        int geomSpanCount = GetMeshDrawSpanCount();
        int geomMirrorSpanCount = GetMeshMirrorDrawSpanCount();
        if (geomSpanCount > 0 || geomMirrorSpanCount > 0)
        {
            geom_ub_frame_t gub = default;
            gub.view_proj = viewProj;

            geom_ub_pass_t gup = default;
            gup.sun_dir_world = MakeVec4(sunWorld.x, sunWorld.y, sunWorld.z, 0.0f);
            gup.sun_color = sunColor;
            gup.flags[0] = frame.debugMode;
            gup.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
            // .xy = origin wrapped to the grid period (grid lines), .zw = full origin (origin axes).
            gup.grid_offset = MakeVec4(frame.gridWrap.x, frame.gridWrap.y, frame.drawOrigin.x, frame.drawOrigin.z);
            gup.view = frame.view;
            gup.cascade_far_view_z = cascadeFarViewZ;
            gup.cascade_texel_world = cascadeTexelWorld;
            gup.cascade_depth_bias = cascadeDepthBias;
            gup.shadow_params = shadowParams;
            for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
                gup.cascade_matrices[i] = cascadeMatrices[i];
            for (int i = 0; i < 9; ++i)
            {
                gup.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
            }
            gup.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

            sg_view geomInstView = GetMeshInstanceView();
            for (int pass = 0; pass < 2; ++pass)
            {
                int spanCount = (pass == 0) ? geomSpanCount : geomMirrorSpanCount;
                if (spanCount == 0)
                {
                    continue;
                }
                sg_apply_pipeline((pass == 0) ? s_gfx.geomPipeline : s_gfx.geomPipelineMirror);
                sg_apply_uniforms(UB_geom_ub_frame, RangeOf(&gub));
                sg_apply_uniforms(UB_geom_ub_pass, RangeOf(&gup));

                for (int i = 0; i < spanCount; ++i)
                {
                    MeshDrawSpan span = (pass == 0) ? GetMeshDrawSpan(i) : GetMeshMirrorDrawSpan(i);

                    sg_bindings bindings = default;
                    bindings.vertex_buffers[0] = span.vbo;
                    bindings.index_buffer = span.ibo;
#if WEB || __ANDROID__
                    bindings.vertex_buffers[INSTANCE_SLOT] = GetMeshInstanceBuffer();
                    bindings.vertex_buffer_offsets[INSTANCE_SLOT] = span.firstInstance * sizeof(geom_instance_t);
#else
                    bindings.views[VIEW_geom_instances] = geomInstView;
#endif
                    bindings.views[VIEW_geom_tex_shadow] = shadowSampleView;
                    bindings.views[VIEW_geom_tex_ibl_spec] = iblSpecView;
                    bindings.views[VIEW_geom_tex_brdf_lut] = iblLutView;
                    bindings.views[VIEW_geom_tex_ao] = aoView;
                    bindings.samplers[SMP_geom_smp_shadow] = shadowSampler;
                    bindings.samplers[SMP_geom_smp_ibl_spec] = iblSpecSampler;
                    bindings.samplers[SMP_geom_smp_brdf_lut] = iblLutSampler;
                    bindings.samplers[SMP_geom_smp_ao] = aoSampler;
                    sg_apply_bindings(in bindings);

                    geom_ub_draw_t gud = default;
                    gud.inst_base[0] = span.firstInstance;
                    sg_apply_uniforms(UB_geom_ub_draw, RangeOf(&gud));

                    sg_draw(0, (uint)span.indexCount, (uint)span.instanceCount);
                }
            }
        }

        // Sky
        // Draw after all opaque shapes. The sky pipeline tests GREATER_EQUAL
        // at NDC z = 0 against the reverse-Z cleared depth (0), so it fills
        // only pixels that no opaque draw touched.
        DrawSky(s_gfx.sun.dirToSun, s_gfx.turbidity, frame.cameraPosition, invViewProj, frame.zUp);
    }

    // Depth-only pre-pass. Renders all opaque shapes from the main camera
    // into two attachments owned by the gtao module:
    //   * R32F color attachment, positive linear view-space depth. Sampled
    //     by the GTAO compute pipeline.
    //   * D32F depth attachment, reverse-Z clip depth, transient, rasterizer
    //     / early-Z only. Never sampled, but required so overlapping
    //     primitives get correct closest-fragment selection in the R32F
    // color attachment.
    //
    // Sphere/capsule pipelines reuse the lit impostor ray-cast (writes the
    // analytic surface's linear depth + gl_FragDepth), cube/geom use the
    // standard raster path.
    //
    // Color attachment is cleared to (SKY_SENTINEL, 0, 0, 0) with
    // SKY_SENTINEL = 1e9 so sky pixels (which no draw touches) carry an
    // unmistakably-far depth value while staying well-defined for the later
    // bilateral-upsample depth-diff math.
    private static void DepthPrepass(int targetWidth, int targetHeight, Mat4 view, Mat4 viewProj, b3Vec3 camera_pos_world)
    {
        sg_pass pass = default;
        pass.action.colors[0].load_action = SG_LOADACTION_CLEAR;
        pass.action.colors[0].clear_value.r = 1.0e9f; // sky sentinel
        pass.action.colors[0].clear_value.g = 0.0f;
        pass.action.colors[0].clear_value.b = 0.0f;
        pass.action.colors[0].clear_value.a = 0.0f;
        pass.action.colors[0].store_action = SG_STOREACTION_STORE;
        pass.action.depth.load_action = SG_LOADACTION_CLEAR;
        pass.action.depth.clear_value = 0.0f; // reverse-Z far
        // STORE rather than DONTCARE: the transparent pass re-attaches
        // this depth view as its depth_stencil and LOADs it for depth-test
        // against the opaque scene.
        pass.action.depth.store_action = SG_STOREACTION_STORE;
        pass.attachments.colors[0] = GetLinearDepthAttachmentView();
        pass.attachments.depth_stencil = GetPrepassDepthAttachmentView();
        sg_push_debug_group("depth_prepass");
        sg_begin_pass(in pass);

        sg_apply_viewport(0, 0, targetWidth, targetHeight, true);

        // Cubes
        if (s_gfx.cubeCount > 0)
        {
            sg_apply_pipeline(s_gfx.depthOnlyCubePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.cubeInstBuf;
#else
            bindings.views[VIEW_depth_only_cube_cube_instances] = s_gfx.cubeInstView;
#endif
            sg_apply_bindings(in bindings);

            depth_only_cube_ub_frame_t ub = default;
            ub.view_proj = viewProj;
            ub.view = view;
            sg_apply_uniforms(UB_depth_only_cube_ub_frame, RangeOf(&ub));

            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.cubeCount);
        }

        // Spheres (analytic impostor)
        if (s_gfx.sphereCount > 0)
        {
            sg_apply_pipeline(s_gfx.depthOnlySpherePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.sphereInstBuf;
#else
            bindings.views[VIEW_depth_only_sphere_instances] = s_gfx.sphereInstView;
#endif
            sg_apply_bindings(in bindings);

            depth_only_sphere_ub_frame_t sub = default;
            sub.view_proj = viewProj;
            sg_apply_uniforms(UB_depth_only_sphere_ub_frame, RangeOf(&sub));

            depth_only_sphere_ub_pass_t spp = default;
            spp.view_proj = viewProj;
            spp.view = view;
            spp.camera_pos = MakeVec4(camera_pos_world.x, camera_pos_world.y, camera_pos_world.z, 0.0f);
            sg_apply_uniforms(UB_depth_only_sphere_ub_pass, RangeOf(&spp));

            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.sphereCount);
        }

        // Capsules (analytic impostor)
        if (s_gfx.capsuleCount > 0)
        {
            sg_apply_pipeline(s_gfx.depthOnlyCapsulePipeline);
            sg_bindings bindings = default;
            bindings.vertex_buffers[0] = s_gfx.vbuf;
            bindings.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
            bindings.vertex_buffers[INSTANCE_SLOT] = s_gfx.capsuleInstBuf;
#else
            bindings.views[VIEW_depth_only_capsule_instances] = s_gfx.capsuleInstView;
#endif
            sg_apply_bindings(in bindings);

            depth_only_capsule_ub_frame_t cub = default;
            cub.view_proj = viewProj;
            sg_apply_uniforms(UB_depth_only_capsule_ub_frame, RangeOf(&cub));

            depth_only_capsule_ub_pass_t cpp = default;
            cpp.view_proj = viewProj;
            cpp.view = view;
            cpp.camera_pos = MakeVec4(camera_pos_world.x, camera_pos_world.y, camera_pos_world.z, 0.0f);
            sg_apply_uniforms(UB_depth_only_capsule_ub_pass, RangeOf(&cpp));

            sg_draw(0, CUBE_INDEX_COUNT, (uint)s_gfx.capsuleCount);
        }

        // Triangle geometries (hulls/meshes/heightfields)
        int geomSpanCount = GetMeshDrawSpanCount();
        int geomMirrorSpanCount = GetMeshMirrorDrawSpanCount();
        if (geomSpanCount > 0 || geomMirrorSpanCount > 0)
        {
            depth_only_geom_ub_frame_t gub = default;
            gub.view_proj = viewProj;
            gub.view = view;

            sg_view geomInstView = GetMeshInstanceView();

            // 0 for normal and 1 for reflect geometry (non-uniform scale polarity)
            for (int j = 0; j < 2; ++j)
            {
                int spanCount = (j == 0) ? geomSpanCount : geomMirrorSpanCount;
                if (spanCount == 0)
                {
                    continue;
                }
                sg_apply_pipeline((j == 0) ? s_gfx.depthOnlyGeomPipeline : s_gfx.depthOnlyGeomPipelineMirror);
                sg_apply_uniforms(UB_depth_only_geom_ub_frame, RangeOf(&gub));

                for (int i = 0; i < spanCount; ++i)
                {
                    MeshDrawSpan span = (j == 0) ? GetMeshDrawSpan(i) : GetMeshMirrorDrawSpan(i);

                    sg_bindings bindings = default;
                    bindings.vertex_buffers[0] = span.vbo;
                    bindings.index_buffer = span.ibo;
#if WEB || __ANDROID__
                    bindings.vertex_buffers[INSTANCE_SLOT] = GetMeshInstanceBuffer();
                    bindings.vertex_buffer_offsets[INSTANCE_SLOT] = span.firstInstance * sizeof(geom_instance_t);
#else
                    bindings.views[VIEW_depth_only_geom_instances] = geomInstView;
#endif
                    sg_apply_bindings(in bindings);

                    depth_only_geom_ub_draw_t gud = default;
                    gud.inst_base[0] = span.firstInstance;
                    sg_apply_uniforms(UB_depth_only_geom_ub_draw, RangeOf(&gud));

                    sg_draw(0, (uint)span.indexCount, (uint)span.instanceCount);
                }
            }
        }

        sg_end_pass();
        sg_pop_debug_group();
    }

    // Cascade fitting + caster passes. Runs before the main pass so the lit
    // shaders can sample populated shadow data.
    //
    // When `castersEnabled` is false (FrameInput.disable_shadows = true) each
    // cascade pass is opened and immediately closed, the pass clears the
    // attachment to depth=1.0, which the LESS_EQUAL comparison sampler reads
    // as "lit" for every fragment, so lit shaders see no shadows without
    // needing a shader-side branch.
    private static void RenderShadowCascades(in FrameInput frame, bool castersEnabled)
    {
        FitShadows(in frame.viewInv, in frame.proj);
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
        {
            if (castersEnabled)
            {
                DrawShadowCascade(i);
            }
            else
            {
                sg_push_debug_group(s_cascadeClearMarkers[i]);
                BeginShadowPass(i);
                EndShadowPass();
                sg_pop_debug_group();
            }
        }
    }

    // All pre-scene work (instance upload, IBL regen, shadow cascades, GTAO chain).
    private static void PreSceneWork(int width, int height, in FrameInput frame)
    {
        UploadInstances();

        // IBL regen must run before the main pass starts
        RebuildImageBasedLightingIfDirty(s_gfx.sun.dirToSun, s_gfx.turbidity, frame.zUp);

        RenderShadowCascades(in frame, frame.disableShadows == false);

        ResizeGTAO(width, height);

        Mat4 view_proj = MulMM4(frame.proj, frame.view);
        DepthPrepass(width, height, frame.view, view_proj, frame.cameraPosition);

        if (frame.disableAmbientOcclusion == false)
        {
            PrefilterDepth(in frame.proj, width, height);
            ComputeNoisyResult(in frame.proj, width, height);
            Denoise(in frame.proj, width, height);
        }
        else
        {
            ClearAmbientOcclusion();
        }
    }

    // Renders the opaque scene into the HDR scene target (RGBA16F MSAA ->
    // single-sample resolve). Pass action clears the MSAA color to a dark
    // background (covered by the sky on every visible pixel) and the MSAA
    // depth to the reverse-Z far value.
    private static void DrawSceneIntoHdr(int width, int height, in FrameInput frame)
    {
        ResizeSceneTarget(width, height);

        sg_pass pass = default;
        pass.action = MakeSceneClear();

        // Resolve store-action defaults to STORE when a resolve view is bound.
        // Sample the resolve image from the tone-map pass.
        pass.attachments = GetSceneTargetAttachments();
        sg_push_debug_group("scene_hdr");
        sg_begin_pass(in pass);
        DrawScene(width, height, in frame);

        // Edge overlay drawn inside the MSAA scene pass so edges get the same MSAA as the opaque shapes.
        RenderEdgesInMSAA(width, height, in frame.view, in frame.proj, GetMeshInstanceView(), GetTransparentMeshInstanceView(),
            in s_gfx.edgeOverlay);
        sg_end_pass();
        sg_pop_debug_group();
    }

    // Transparent pass
    //
    // Runs after the scene is drawn into HDR resolve and before tone-map.
    // Attachments:
    // * colors[0] = scene resolve image (LOAD), so we blend over the
    // resolved opaque scene rather than overwriting it.
    // * depth_stencil = GTAO prepass depth (LOAD), so depth-test against
    // the opaque scene works. Single-sample, matches the prepass image
    // format. Depth write is OFF on the transparent pipelines.
    //
    // Order across shape types is realized through a back-to-front sort on the
    // view-space Z of each instance's world-space origin. Per shape kind, the
    // per-instance pick is via inst_base (UBO at binding=2) so each transparent
    // draw is one sg_draw(0, indexCount, 1).

    private enum TransparentShapeKind
    {
        TRANSPARENT_KIND_CUBE = 0,
        TRANSPARENT_KIND_SPHERE,
        TRANSPARENT_KIND_CAPSULE,
        TRANSPARENT_KIND_MESH,
    }

    private struct TransparentRef
    {
        public float viewZ; // positive = farther from camera
        public ushort kind;
        public ushort srcIndex; // arena index for cube/sphere/capsule, xpDraws[] index for geom
    }

    // Static scratch sized to hold every instance the four streams can emit:
    // three primitive streams capped at TRANSPARENT_SHAPE_CAPACITY each, plus the
    // geom stream capped at MAX_GEOM_XP_INSTANCES_GLOBAL. The geom cap dwarfs the
    // others, so a uniform multiple of the small cap would overflow.
    private static readonly TransparentRef[] s_refs = new TransparentRef[3 * TRANSPARENT_SHAPE_CAPACITY + MAX_GEOM_XP_INSTANCES_GLOBAL];

    // Back-to-front: larger viewZ first. C: LESS(i, j) refs[i].viewZ > refs[j].viewZ through QSORT.
    // Span.Sort with a cached static comparison (no per-frame delegate/closure allocation); unstable like the C
    // quicksort, so the order of equal-depth instances may differ from the native build.
    private static readonly Comparison<TransparentRef> s_backToFront =
        static (a, b) => a.viewZ > b.viewZ ? -1 : (b.viewZ > a.viewZ ? 1 : 0);

    // Project an instance's world-space origin to view-space and return the
    // positive distance (-view_pos.z). Matches the lit shaders' view_z convention.
    private static float ComputeOriginViewZ(in Mat4 view, b3Vec3 origin)
    {
        Vec4 viewPos = MulMV4(view, MakeVec4(origin.x, origin.y, origin.z, 1.0f));
        return -viewPos.z;
    }

    // Draw transparent shapes into the MSAA resolved target
    private static void DrawTransparentIntoResolve(int width, int height, in FrameInput frame)
    {
        int cubeXp = (int)s_gfx.cubeCountXp;
        int sphereXp = (int)s_gfx.sphereCountXp;
        int capsuleXp = (int)s_gfx.capsuleCountXp;
        int geomXp = GetTransparentMeshInstanceCount();
        int total = cubeXp + sphereXp + capsuleXp + geomXp;
        if (total <= 0)
        {
            return;
        }

        TransparentRef[] refs = s_refs;
        int n = 0;

        for (int i = 0; i < cubeXp; ++i)
        {
            cube_instance_t* inst = &s_gfx.cubeBaseXp[i];
            b3Vec3 origin = V3(inst->xform_row0.w, inst->xform_row1.w, inst->xform_row2.w);
            refs[n].viewZ = ComputeOriginViewZ(in frame.view, origin);
            refs[n].kind = (ushort)TransparentShapeKind.TRANSPARENT_KIND_CUBE;
            refs[n].srcIndex = (ushort)i;
            ++n;
        }
        for (int i = 0; i < sphereXp; ++i)
        {
            sphere_instance_t* inst = &s_gfx.sphereBaseXp[i];
            b3Vec3 origin = V3(inst->xform_row0.w, inst->xform_row1.w, inst->xform_row2.w);
            refs[n].viewZ = ComputeOriginViewZ(in frame.view, origin);
            refs[n].kind = (ushort)TransparentShapeKind.TRANSPARENT_KIND_SPHERE;
            refs[n].srcIndex = (ushort)i;
            ++n;
        }
        for (int i = 0; i < capsuleXp; ++i)
        {
            capsule_instance_t* inst = &s_gfx.capsuleBaseXp[i];
            b3Vec3 origin = V3(inst->xform_row0.w, inst->xform_row1.w, inst->xform_row2.w);
            refs[n].viewZ = ComputeOriginViewZ(in frame.view, origin);
            refs[n].kind = (ushort)TransparentShapeKind.TRANSPARENT_KIND_CAPSULE;
            refs[n].srcIndex = (ushort)i;
            ++n;
        }
        for (int i = 0; i < geomXp; ++i)
        {
            MeshXpInstance xp = GetTransparentMeshInstance(i);
            refs[n].viewZ = ComputeOriginViewZ(in frame.view, xp.origin);
            refs[n].kind = (ushort)TransparentShapeKind.TRANSPARENT_KIND_MESH;
            refs[n].srcIndex = (ushort)i;
            ++n;
        }

        // Back-to-front: larger viewZ first.
        refs.AsSpan(0, n).Sort(s_backToFront);

        // Build per-shape ub_frame / ub_pass once
        // Mirrors DrawScene, the transparent pass needs the same lighting +
        // shadow + IBL + AO context. Computed once outside the draw loop, then
        // re-applied each time the pipeline switches to a new shape kind.
        Mat4 view_proj = MulMM4(frame.proj, frame.view);
        Mat4 inv_view_proj = MulMM4(frame.viewInv, frame.projInv);
        float w = (float)width;
        float h = (float)height;
        Vec4 viewport = MakeVec4(w, h, w > 0.0f ? 1.0f / w : 0.0f, h > 0.0f ? 1.0f / h : 0.0f);

        b3Vec3 sunWorld = s_gfx.sun.dirToSun;
        b3Vec3 sunView = b3Normalize(TransformDir(frame.view, sunWorld));
        float str = s_gfx.sun.strength * B3_PI;
        Vec4 sunColor = MakeVec4(s_gfx.sun.color.x * str, s_gfx.sun.color.y * str, s_gfx.sun.color.z * str, s_gfx.sun.ambient);

        sg_backend backend = sg_query_backend();
        float uvYSign = (backend == SG_BACKEND_GLCORE || backend == SG_BACKEND_GLES3) ? 1.0f : -1.0f;
        Vec4 shadowParams = MakeVec4(uvYSign, GetShadowTexelSize(), 0.0f, 0.0f);
        Vec4 cascadeFarViewZ = PackCascades(&GetCascadeFarViewZ);
        Vec4 cascadeTexelWorld = PackCascades(&GetCascadeTexelWorld);
        Vec4 cascadeDepthBias = PackCascades(&GetCascadeDepthBias);
        Mat4* cascadeMatrices = stackalloc Mat4[SHADOW_CASCADE_COUNT];
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
        {
            cascadeMatrices[i] = GetCascadeMatrix(i);
        }
        sg_view shadowSampleView = GetShadowSampleView();
        sg_sampler shadowSampler = GetShadowSampler();

        sg_view iblSpecView = GetIblSpecularView();
        sg_sampler iblSpecSampler = GetIblSpecularSampler();
        sg_view iblLutView = GetIblBrdfLutView();
        sg_sampler iblLutSampler = GetIblBrdfLutSampler();
        float iblMaxLod = GetIblSpecularMaxLod();
        // ibl_params.y: 1.0 = IBL ambient, 0.0 = legacy flat ambient. Shared
        // across all four lit pipelines' ub_pass below.
        float iblEnabledFlag = s_gfx.iblEnabled ? 1.0f : 0.0f;
        b3Vec3* iblSh = stackalloc b3Vec3[9];
        GetIblSphericalHarmonicCoefficients(iblSh);
        sg_view aoView = GetAOResultSampleView();
        sg_sampler aoSampler = GetAOLinearSampler();

        ub_frame_t cubeFrame = default;
        cubeFrame.view = frame.view;
        cubeFrame.proj = frame.proj;
        cubeFrame.view_proj = view_proj;
        cubeFrame.inv_view_proj = inv_view_proj;
        cubeFrame.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, frame.time);
        cubeFrame.viewport = viewport;

        ub_pass_t cubePass = default;
        cubePass.sun_dir_view = MakeVec4(sunView.x, sunView.y, sunView.z, 0.0f);
        cubePass.sun_color = sunColor;
        cubePass.flags[0] = frame.debugMode;
        cubePass.cascade_far_view_z = cascadeFarViewZ;
        cubePass.cascade_texel_world = cascadeTexelWorld;
        cubePass.cascade_depth_bias = cascadeDepthBias;
        cubePass.shadow_params = shadowParams;
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
        {
            cubePass.cascade_matrices[i] = cascadeMatrices[i];
        }
        cubePass.view = frame.view;
        cubePass.camera_pos_world = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
        for (int i = 0; i < 9; ++i)
        {
            cubePass.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
        }
        cubePass.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

        sphere_ub_frame_t sphereFrame = default;
        sphereFrame.view_proj = view_proj;
        sphere_ub_pass_t spherePass = default;
        spherePass.sun_dir_world = MakeVec4(sunWorld.x, sunWorld.y, sunWorld.z, 0.0f);
        spherePass.sun_color = sunColor;
        spherePass.flags[0] = frame.debugMode;
        spherePass.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
        spherePass.view_proj = view_proj;
        spherePass.view = frame.view;
        spherePass.cascade_far_view_z = cascadeFarViewZ;
        spherePass.cascade_texel_world = cascadeTexelWorld;
        spherePass.cascade_depth_bias = cascadeDepthBias;
        spherePass.shadow_params = shadowParams;
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
            spherePass.cascade_matrices[i] = cascadeMatrices[i];
        for (int i = 0; i < 9; ++i)
            spherePass.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
        spherePass.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

        capsule_ub_frame_t capsuleFrame = default;
        capsuleFrame.view_proj = view_proj;
        capsule_ub_pass_t capsulePass = default;
        capsulePass.sun_dir_world = MakeVec4(sunWorld.x, sunWorld.y, sunWorld.z, 0.0f);
        capsulePass.sun_color = sunColor;
        capsulePass.flags[0] = frame.debugMode;
        capsulePass.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
        capsulePass.view_proj = view_proj;
        capsulePass.view = frame.view;
        capsulePass.cascade_far_view_z = cascadeFarViewZ;
        capsulePass.cascade_texel_world = cascadeTexelWorld;
        capsulePass.cascade_depth_bias = cascadeDepthBias;
        capsulePass.shadow_params = shadowParams;
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
            capsulePass.cascade_matrices[i] = cascadeMatrices[i];
        for (int i = 0; i < 9; ++i)
            capsulePass.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
        capsulePass.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

        geom_ub_frame_t geomFrame = default;
        geomFrame.view_proj = view_proj;
        geom_ub_pass_t geomPass = default;
        geomPass.sun_dir_world = MakeVec4(sunWorld.x, sunWorld.y, sunWorld.z, 0.0f);
        geomPass.sun_color = sunColor;
        geomPass.flags[0] = frame.debugMode;
        geomPass.camera_pos = MakeVec4(frame.cameraPosition.x, frame.cameraPosition.y, frame.cameraPosition.z, 0.0f);
        // .xy = origin wrapped to the grid period (grid lines), .zw = full origin (origin axes).
        geomPass.grid_offset = MakeVec4(frame.gridWrap.x, frame.gridWrap.y, frame.drawOrigin.x, frame.drawOrigin.z);
        geomPass.view = frame.view;
        geomPass.cascade_far_view_z = cascadeFarViewZ;
        geomPass.cascade_texel_world = cascadeTexelWorld;
        geomPass.cascade_depth_bias = cascadeDepthBias;
        geomPass.shadow_params = shadowParams;
        for (int i = 0; i < SHADOW_CASCADE_COUNT; ++i)
            geomPass.cascade_matrices[i] = cascadeMatrices[i];
        for (int i = 0; i < 9; ++i)
            geomPass.sh[i] = MakeVec4(iblSh[i].x, iblSh[i].y, iblSh[i].z, 0.0f);
        geomPass.ibl_params = MakeVec4(iblMaxLod, iblEnabledFlag, 0.0f, 0.0f);

        // Begin transparent pass
        sg_pass pass = default;
        pass.action.colors[0].load_action = SG_LOADACTION_LOAD;
        pass.action.colors[0].store_action = SG_STOREACTION_STORE;
        pass.action.depth.load_action = SG_LOADACTION_LOAD;
        pass.action.depth.store_action = SG_STOREACTION_DONTCARE;
        pass.attachments.colors[0] = GetSceneTargetResolveColorAttachView();
        pass.attachments.depth_stencil = GetPrepassDepthAttachmentView();
        pass.label = "transparent_pass";
        sg_push_debug_group("transparent");
        sg_begin_pass(in pass);
        sg_apply_viewport(0, 0, width, height, true);

        // forces first-iteration pipeline + bindings + uniforms apply
        int currentKind = -1;
        sg_buffer currentGeomVbo = default;
        sg_buffer currentGeomIbo = default;
#if WEB || __ANDROID__
        // the current kind's bindings, re-applied per draw with that instance's buffer offset
        sg_bindings webXpBindings = default;
#endif

        for (int i = 0; i < n; ++i)
        {
            TransparentRef @ref = refs[i];

            if ((int)@ref.kind != currentKind)
            {
                switch ((TransparentShapeKind)@ref.kind)
                {
                    case TransparentShapeKind.TRANSPARENT_KIND_CUBE:
                    {
                        sg_apply_pipeline(s_gfx.cubePipelineXp);
                        sg_bindings b = default;
                        b.vertex_buffers[0] = s_gfx.vbuf;
                        b.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
                        b.vertex_buffers[INSTANCE_SLOT] = s_gfx.cubeInstBufXp;
#else
                        b.views[VIEW_cube_instances] = s_gfx.cubeInstViewXp;
#endif
                        b.views[VIEW_tex_shadow] = shadowSampleView;
                        b.views[VIEW_tex_ibl_spec] = iblSpecView;
                        b.views[VIEW_tex_brdf_lut] = iblLutView;
                        b.views[VIEW_tex_ao] = aoView;
                        b.samplers[SMP_smp_shadow] = shadowSampler;
                        b.samplers[SMP_smp_ibl_spec] = iblSpecSampler;
                        b.samplers[SMP_smp_brdf_lut] = iblLutSampler;
                        b.samplers[SMP_smp_ao] = aoSampler;
                        sg_apply_bindings(in b);
#if WEB || __ANDROID__
                        webXpBindings = b;
#endif
                        sg_apply_uniforms(UB_ub_frame, RangeOf(&cubeFrame));
                        sg_apply_uniforms(UB_ub_pass, RangeOf(&cubePass));
                    }
                    break;
                    case TransparentShapeKind.TRANSPARENT_KIND_SPHERE:
                    {
                        sg_apply_pipeline(s_gfx.spherePipelineXp);
                        sg_bindings b = default;
                        b.vertex_buffers[0] = s_gfx.vbuf;
                        b.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
                        b.vertex_buffers[INSTANCE_SLOT] = s_gfx.sphereInstBufXp;
#else
                        b.views[VIEW_sphere_instances] = s_gfx.sphereInstViewXp;
#endif
                        b.views[VIEW_sphere_tex_shadow] = shadowSampleView;
                        b.views[VIEW_sphere_tex_ibl_spec] = iblSpecView;
                        b.views[VIEW_sphere_tex_brdf_lut] = iblLutView;
                        b.views[VIEW_sphere_tex_ao] = aoView;
                        b.samplers[SMP_sphere_smp_shadow] = shadowSampler;
                        b.samplers[SMP_sphere_smp_ibl_spec] = iblSpecSampler;
                        b.samplers[SMP_sphere_smp_brdf_lut] = iblLutSampler;
                        b.samplers[SMP_sphere_smp_ao] = aoSampler;
                        sg_apply_bindings(in b);
#if WEB || __ANDROID__
                        webXpBindings = b;
#endif
                        sg_apply_uniforms(UB_sphere_ub_frame, RangeOf(&sphereFrame));
                        sg_apply_uniforms(UB_sphere_ub_pass, RangeOf(&spherePass));
                    }
                    break;
                    case TransparentShapeKind.TRANSPARENT_KIND_CAPSULE:
                    {
                        sg_apply_pipeline(s_gfx.capsulePipelineXp);
                        sg_bindings b = default;
                        b.vertex_buffers[0] = s_gfx.vbuf;
                        b.index_buffer = s_gfx.ibuf;
#if WEB || __ANDROID__
                        b.vertex_buffers[INSTANCE_SLOT] = s_gfx.capsuleInstBufXp;
#else
                        b.views[VIEW_capsule_instances] = s_gfx.capsuleInstViewXp;
#endif
                        b.views[VIEW_capsule_tex_shadow] = shadowSampleView;
                        b.views[VIEW_capsule_tex_ibl_spec] = iblSpecView;
                        b.views[VIEW_capsule_tex_brdf_lut] = iblLutView;
                        b.views[VIEW_capsule_tex_ao] = aoView;
                        b.samplers[SMP_capsule_smp_shadow] = shadowSampler;
                        b.samplers[SMP_capsule_smp_ibl_spec] = iblSpecSampler;
                        b.samplers[SMP_capsule_smp_brdf_lut] = iblLutSampler;
                        b.samplers[SMP_capsule_smp_ao] = aoSampler;
                        sg_apply_bindings(in b);
#if WEB || __ANDROID__
                        webXpBindings = b;
#endif
                        sg_apply_uniforms(UB_capsule_ub_frame, RangeOf(&capsuleFrame));
                        sg_apply_uniforms(UB_capsule_ub_pass, RangeOf(&capsulePass));
                    }
                    break;
                    case TransparentShapeKind.TRANSPARENT_KIND_MESH:
                    {
                        sg_apply_pipeline(s_gfx.geomPipelineXp);
                        sg_apply_uniforms(UB_geom_ub_frame, RangeOf(&geomFrame));
                        sg_apply_uniforms(UB_geom_ub_pass, RangeOf(&geomPass));
                        // Geom bindings rebound per draw below (per-entry
                        // vbo/ibo). Reset the tracker so the first geom draw
                        // applies bindings.
                        currentGeomVbo.id = 0;
                        currentGeomIbo.id = 0;
                    }
                    break;
                }
                currentKind = (int)@ref.kind;
            }

            switch ((TransparentShapeKind)@ref.kind)
            {
                case TransparentShapeKind.TRANSPARENT_KIND_CUBE:
                {
                    ub_draw_t ud = default;
                    ud.inst_base[0] = (int)@ref.srcIndex;
#if WEB || __ANDROID__
                    webXpBindings.vertex_buffer_offsets[INSTANCE_SLOT] = (int)@ref.srcIndex * sizeof(cube_instance_t);
                    sg_apply_bindings(in webXpBindings);
#endif
                    sg_apply_uniforms(UB_ub_draw, RangeOf(&ud));
                    sg_draw(0, CUBE_INDEX_COUNT, 1);
                }
                break;
                case TransparentShapeKind.TRANSPARENT_KIND_SPHERE:
                {
                    sphere_ub_draw_t sd = default;
                    sd.inst_base[0] = (int)@ref.srcIndex;
#if WEB || __ANDROID__
                    webXpBindings.vertex_buffer_offsets[INSTANCE_SLOT] = (int)@ref.srcIndex * sizeof(sphere_instance_t);
                    sg_apply_bindings(in webXpBindings);
#endif
                    sg_apply_uniforms(UB_sphere_ub_draw, RangeOf(&sd));
                    sg_draw(0, CUBE_INDEX_COUNT, 1);
                }
                break;
                case TransparentShapeKind.TRANSPARENT_KIND_CAPSULE:
                {
                    capsule_ub_draw_t cd = default;
                    cd.inst_base[0] = (int)@ref.srcIndex;
#if WEB || __ANDROID__
                    webXpBindings.vertex_buffer_offsets[INSTANCE_SLOT] = (int)@ref.srcIndex * sizeof(capsule_instance_t);
                    sg_apply_bindings(in webXpBindings);
#endif
                    sg_apply_uniforms(UB_capsule_ub_draw, RangeOf(&cd));
                    sg_draw(0, CUBE_INDEX_COUNT, 1);
                }
                break;
                case TransparentShapeKind.TRANSPARENT_KIND_MESH:
                {
                    MeshXpInstance xp = GetTransparentMeshInstance((int)@ref.srcIndex);
#if WEB || __ANDROID__
                    if (true) // the instance offset changes every draw
#else
                    if (xp.vbo.id != currentGeomVbo.id || xp.ibo.id != currentGeomIbo.id)
#endif
                    {
                        sg_bindings b = default;
                        b.vertex_buffers[0] = xp.vbo;
                        b.index_buffer = xp.ibo;
#if WEB || __ANDROID__
                        b.vertex_buffers[INSTANCE_SLOT] = GetTransparentMeshInstanceBuffer();
                        b.vertex_buffer_offsets[INSTANCE_SLOT] = xp.firstInstance * sizeof(geom_instance_t);
#else
                        b.views[VIEW_geom_instances] = GetTransparentMeshInstanceView();
#endif
                        b.views[VIEW_geom_tex_shadow] = shadowSampleView;
                        b.views[VIEW_geom_tex_ibl_spec] = iblSpecView;
                        b.views[VIEW_geom_tex_brdf_lut] = iblLutView;
                        b.views[VIEW_geom_tex_ao] = aoView;
                        b.samplers[SMP_geom_smp_shadow] = shadowSampler;
                        b.samplers[SMP_geom_smp_ibl_spec] = iblSpecSampler;
                        b.samplers[SMP_geom_smp_brdf_lut] = iblLutSampler;
                        b.samplers[SMP_geom_smp_ao] = aoSampler;
                        sg_apply_bindings(in b);
                        currentGeomVbo = xp.vbo;
                        currentGeomIbo = xp.ibo;
                    }
                    geom_ub_draw_t gd = default;
                    gd.inst_base[0] = xp.firstInstance;
                    sg_apply_uniforms(UB_geom_ub_draw, RangeOf(&gd));
                    sg_draw(0, (uint)xp.indexCount, 1);
                }
                break;
            }
        }

        sg_end_pass();
        sg_pop_debug_group();
    }

    // Snapshot per-frame counters into s_gfx.stats. Called at the end of each
    // render path so the panel reads a consistent set. Geom counts are summed
    // across the upload spans recorded by GetMeshDrawSpan(), transparent geom
    // instance count comes from the dedicated accessor.
    private static void PopulateStats(float frameTimeMs)
    {
        RenderStats st = default;
        st.cubeCount = (int)s_gfx.cubeCount;
        st.sphereCount = (int)s_gfx.sphereCount;
        st.capsuleCount = (int)s_gfx.capsuleCount;
        st.cubeCountXp = (int)s_gfx.cubeCountXp;
        st.sphereCountXp = (int)s_gfx.sphereCountXp;
        st.capsuleCountXp = (int)s_gfx.capsuleCountXp;

        int geomSpans = GetMeshDrawSpanCount();
        int geomMirrorSpans = GetMeshMirrorDrawSpanCount();
        st.geomSpanCount = geomSpans + geomMirrorSpans;
        int geomInstSum = 0;
        for (int i = 0; i < geomSpans; ++i)
        {
            geomInstSum += GetMeshDrawSpan(i).instanceCount;
        }
        for (int i = 0; i < geomMirrorSpans; ++i)
        {
            geomInstSum += GetMeshMirrorDrawSpan(i).instanceCount;
        }
        st.geomInstanceCount = geomInstSum;
        st.geomInstanceCountXp = GetTransparentMeshInstanceCount();

        st.lineCount = OverlayLineCount();
        st.pointCount = OverlayPointCount();

        // Approximate draw count: one per non-empty opaque shape stream, one per
        // geom span, one per transparent instance (each gets its own draw call
        // in the sorted pass), plus the line/point pipelines and the always-
        // present sky + tonemap. Shadow caster pass adds one draw per cascade
        // per non-empty caster type. This is a rough indicator, not an exact
        // GPU profile.
        int draws = 0;
        draws += (st.cubeCount > 0) ? 1 : 0;
        draws += (st.sphereCount > 0) ? 1 : 0;
        draws += (st.capsuleCount > 0) ? 1 : 0;
        draws += st.geomSpanCount;
        draws += st.cubeCountXp + st.sphereCountXp + st.capsuleCountXp;
        draws += st.geomInstanceCountXp;
        draws += (st.lineCount > 0) ? 1 : 0;
        draws += (st.pointCount > 0) ? 1 : 0;
        draws += 1; // sky
        draws += 1; // tonemap
        st.drawCallCount = draws;

        st.frameTimeMs = frameTimeMs;
        s_gfx.stats = st;
    }

    public static void RenderFrame(in sg_swapchain swapChain, in FrameInput frame)
    {
        ulong tStart = b3GetTicks();

        s_gfx.cameraState = new CameraState
        {
            view = frame.view,
            viewInv = frame.viewInv,
            proj = frame.proj,
            projInv = frame.projInv,
            viewportW = swapChain.width,
            viewportH = swapChain.height,
        };

        PreSceneWork(swapChain.width, swapChain.height, in frame);
        DrawSceneIntoHdr(swapChain.width, swapChain.height, in frame);
        DrawTransparentIntoResolve(swapChain.width, swapChain.height, in frame);

        // Transparent edge overlay: read+test against the GTAO prepass depth, write
        // into the resolved scene color above the transparent pass. Opaque-
        // arena edges were already drawn into the MSAA scene target inside
        // DrawSceneIntoHdr, this pass picks up the transparent-hull edges
        // that need to sit on top of the transparent blend. (Under the
        // EDGES_TRANSPARENT_INCLUDES_OPAQUE experiment the opaque-arena edges
        // flow through here too.).
        RenderEdgesPostTransparent(swapChain.width, swapChain.height, in frame.view, in frame.proj,
            GetSceneTargetResolveColorAttachView(), GetPrepassDepthAttachmentView(), GetMeshInstanceView(),
            GetTransparentMeshInstanceView(), in s_gfx.edgeOverlay);

        // highlight mask, only when the box3d adapter (or test scene)
        // forwarded hovered/selected shapes for this frame. The mask captures the
        // full unoccluded projection so the outline rings only a shape's outer
        // contour, never its occluders.
        bool drawHighlights = s_gfx.highlight.enabled && HasHighlightMaskContent();
        if (drawHighlights)
        {
            ResizeHighlightTarget(swapChain.width, swapChain.height);
            Mat4 viewProj = MulMM4(frame.proj, frame.view);
            SubmitHighlightMask(swapChain.width, swapChain.height, in viewProj, frame.cameraPosition,
                GetHighlightTargetMaskAttachView(), GetPrepassDepthAttachmentView());
        }

        // tonemap: read the resolved HDR scene color, apply exposure +
        // AgX, write display-encoded sRGB to the swapchain. The outline
        // post-pass piggybacks on the same swapchain pass so the outline
        // composites in display space, behind the UI (which the caller draws
        // after RenderFrame returns).
        sg_pass tmPass = default;
        tmPass.action.colors[0].load_action = SG_LOADACTION_DONTCARE;
        tmPass.swapchain = swapChain;
        sg_push_debug_group("present");
        sg_begin_pass(in tmPass);
        // Swapchain has its own depth attachment (sokol_app default), the
        // tonemap pipeline must declare a matching depth format even though
        // it doesn't read or write depth.
        sg_push_debug_group("tonemap");
        SubmitToneMap(GetSceneTargetResolveSampleView(), swapChain.color_format, swapChain.depth_format, s_gfx.exposureEv,
            s_gfx.tonemapSaturation);
        sg_pop_debug_group();
        if (drawHighlights)
        {
            sg_push_debug_group("highlight_outline");
            SubmitHighlightOutline(GetHighlightTargetMaskSampleView(), swapChain.color_format, swapChain.depth_format,
                in s_gfx.highlight);
            sg_pop_debug_group();
        }
        // overlays, lines + points, drawn post-tonemap so their colors are
        // display-referred (WYSIWYG, consistent with the text labels)
        // rather than run through exposure + AgX. Occlusion modes still sample
        // the GTAO linear-depth pre-pass.
        sg_push_debug_group("overlays");
        OverlaySubmit(swapChain.width, swapChain.height, in frame.view, in frame.viewInv, in frame.proj, in frame.projInv,
            frame.cameraPosition, frame.time, GetLinearDepthSampleView(), GetAOLinearSampler(), swapChain.color_format,
            swapChain.depth_format);
        sg_pop_debug_group();
        // World labels ride the same pass as the overlays, after them so a label
        // reads on top of the primitive it names.
        sg_push_debug_group("world_text");
        WorldTextSubmit(swapChain.width, swapChain.height, in frame.view, in frame.viewInv, in frame.proj, in frame.projInv,
            frame.cameraPosition, frame.time, swapChain.color_format, swapChain.depth_format);
        sg_pop_debug_group();
        sg_end_pass();
        sg_pop_debug_group();

        // No sg_commit here, the caller may append more passes (e.g. the Sokol.GUI
        // overlay) and is responsible for the single per-frame commit.
        PopulateStats(b3GetMilliseconds(tStart));
    }

    // Render the scene into a caller-owned offscreen attachment set. The
    // renderer is host-agnostic. `attachments` describes the tonemap output
    // target (single-sample, sRGB-encoded BGRA8/RGBA8), the renderer owns its
    // own MSAA HDR scene target internally. `outputFormat` is the color format
    // of attachments.colors[0], used to key the tonemap pipeline cache.
    // width/height are the attachment image dimensions, fed into ub_frame.viewport.
    public static void RenderFrameOffscreen(in sg_attachments attachments, sg_pixel_format outputFormat, int width, int height,
        in FrameInput frame)
    {
        ulong tStart = b3GetTicks();

        s_gfx.cameraState = new CameraState
        {
            view = frame.view,
            viewInv = frame.viewInv,
            proj = frame.proj,
            projInv = frame.projInv,
            viewportW = width,
            viewportH = height,
        };

        PreSceneWork(width, height, in frame);
        DrawSceneIntoHdr(width, height, in frame);
        DrawTransparentIntoResolve(width, height, in frame);

        RenderEdgesPostTransparent(width, height, in frame.view, in frame.proj, GetSceneTargetResolveColorAttachView(),
            GetPrepassDepthAttachmentView(), GetMeshInstanceView(), GetTransparentMeshInstanceView(), in s_gfx.edgeOverlay);

        bool drawHighlights = s_gfx.highlight.enabled && HasHighlightMaskContent();
        if (drawHighlights)
        {
            ResizeHighlightTarget(width, height);
            Mat4 viewProj = MulMM4(frame.proj, frame.view);
            SubmitHighlightMask(width, height, in viewProj, frame.cameraPosition, GetHighlightTargetMaskAttachView(),
                GetPrepassDepthAttachmentView());
        }

        sg_pass tmPass = default;
        tmPass.action.colors[0].load_action = SG_LOADACTION_DONTCARE;
        tmPass.attachments = attachments;
        sg_push_debug_group("present_offscreen");
        sg_begin_pass(in tmPass);
        // Offscreen test targets are color-only (no depth attachment), the
        // pipeline declares NONE for depth so sokol's validation passes.
        sg_push_debug_group("tonemap");
        SubmitToneMap(GetSceneTargetResolveSampleView(), outputFormat, SG_PIXELFORMAT_NONE, s_gfx.exposureEv,
            s_gfx.tonemapSaturation);
        sg_pop_debug_group();
        if (drawHighlights)
        {
            sg_push_debug_group("highlight_outline");
            SubmitHighlightOutline(GetHighlightTargetMaskSampleView(), outputFormat, SG_PIXELFORMAT_NONE, in s_gfx.highlight);
            sg_pop_debug_group();
        }
        // overlays, drawn post-tonemap (display-referred). The offscreen
        // test target is color-only, so depth format is NONE.
        sg_push_debug_group("overlays");
        OverlaySubmit(width, height, in frame.view, in frame.viewInv, in frame.proj, in frame.projInv, frame.cameraPosition,
            frame.time, GetLinearDepthSampleView(), GetAOLinearSampler(), outputFormat, SG_PIXELFORMAT_NONE);
        sg_pop_debug_group();
        sg_push_debug_group("world_text");
        WorldTextSubmit(width, height, in frame.view, in frame.viewInv, in frame.proj, in frame.projInv, frame.cameraPosition,
            frame.time, outputFormat, SG_PIXELFORMAT_NONE);
        sg_pop_debug_group();
        sg_end_pass();
        sg_pop_debug_group();

        // The offscreen entry point has no host pass after it, so it commits itself (as the C does) - except inside
        // RenderFrameScaled, whose blit and the GUI still follow in the same frame.
        if (!s_offscreenNoCommit) sg_commit();

        PopulateStats(b3GetMilliseconds(tStart));
    }

    // Exposure stop applied by the AgX tone map pass (final image multiplied
    // by pow(2, ev) before tone map).
    public static void SetExposure(float ev)
    {
        s_gfx.exposureEv = ev;
    }

    public static float GetExposure()
    {
        return s_gfx.exposureEv;
    }

    // AgX-look saturation applied by the tone map pass after the AgX sigmoid.
    // 1.0 (default) is AgX's stock Standard look. >1.0 counteracts the
    // path-to-white desaturation for punchier debug colors, <1.0 mutes them.
    public static void SetToneMapSaturation(float saturation)
    {
        s_gfx.tonemapSaturation = saturation;
    }

    public static float GetToneMapSaturation()
    {
        return s_gfx.tonemapSaturation;
    }

    // Toggle image-based lighting (IBL). Ambient comes from the procedural sky
    // (diffuse SH + prefiltered specular). When disabled, lit shapes fall back
    // to flat ambient, base_color * sun.ambient. Does not affect the sky background.
    public static void SetIblEnabled(bool enabled)
    {
        s_gfx.iblEnabled = enabled;
    }

    public static bool GetIblEnabled()
    {
        return s_gfx.iblEnabled;
    }

    // C takes a pointer and ignores NULL; an `in` reference cannot be null.
    public static void SetEdgeOverlayParams(in EdgeOverlayParams settings)
    {
        s_gfx.edgeOverlay = settings;
    }

    public static EdgeOverlayParams GetEdgeOverlayParams()
    {
        return s_gfx.edgeOverlay;
    }

    // Body highlighting parameters
    public static void SetHighlightParams(in HighlightParams @params)
    {
        s_gfx.highlight = @params;
    }

    public static HighlightParams GetHighlightParams()
    {
        return s_gfx.highlight;
    }

    public static Sun GetSun()
    {
        return s_gfx.sun;
    }

    // Preetham turbidity, fed to both the sky pass and the IBL cube map rebuild.
    public static void SetSkyTurbidity(float t)
    {
        if (t < 1.0f)
            t = 1.0f;
        if (t != s_gfx.turbidity)
        {
            s_gfx.turbidity = t;
            MarkIblDirty();
        }
    }

    public static float GetSkyTurbidity()
    {
        return s_gfx.turbidity;
    }

    public static RenderStats GetRenderStats()
    {
        return s_gfx.stats;
    }

    public static CameraState GetCameraState()
    {
        return s_gfx.cameraState;
    }

    // Cube proxy buffer shared by sphere and capsule impostors
    public static sg_buffer GetCubeProxyVertexBuffer()
    {
        return s_gfx.vbuf;
    }

    public static sg_buffer GetCubeProxyIndexBuffer()
    {
        return s_gfx.ibuf;
    }

    public static int GetCubeProxyIndexCount()
    {
        return (int)CUBE_INDEX_COUNT;
    }

    public static void ShutdownRenderer()
    {
        ShutdownRenderScale();
        OverlayShutdown();
        WorldTextShutdown();
        ShutdownHighlightOutline();
        HighlightMaskShutdown();
        ShutdownHighlightTarget();
        ShutdownEdges();
        ShutdownToneMap();
        ShutdownSceneTarget();
        ShutdownAmbientOcclusion();
        sg_destroy_pipeline(s_gfx.depthOnlyGeomPipelineMirror);
        sg_destroy_pipeline(s_gfx.depthOnlyGeomPipeline);
        sg_destroy_shader(s_gfx.depthOnlyGeomShader);
        sg_destroy_pipeline(s_gfx.depthOnlyCapsulePipeline);
        sg_destroy_shader(s_gfx.depthOnlyCapsuleShader);
        sg_destroy_pipeline(s_gfx.depthOnlySpherePipeline);
        sg_destroy_shader(s_gfx.depthOnlySphereShader);
        sg_destroy_pipeline(s_gfx.depthOnlyCubePipeline);
        sg_destroy_shader(s_gfx.depthOnlyCubeShader);
        ShutdownImageBasedLighting();
        ShutdownSky();
        sg_destroy_pipeline(s_gfx.shadowCapsulePipeline);
        sg_destroy_shader(s_gfx.shadowCapsuleShader);
        sg_destroy_pipeline(s_gfx.shadowSpherePipeline);
        sg_destroy_shader(s_gfx.shadowSphereShader);
        sg_destroy_pipeline(s_gfx.shadowGeomPipelineMirror);
        sg_destroy_pipeline(s_gfx.shadowGeomPipeline);
        sg_destroy_shader(s_gfx.shadowGeomShader);
        sg_destroy_pipeline(s_gfx.shadowCubePipeline);
        sg_destroy_shader(s_gfx.shadowCubeShader);
        ShutdownShadows();
        sg_destroy_pipeline(s_gfx.geomPipelineXp);
        sg_destroy_pipeline(s_gfx.geomPipelineMirror);
        sg_destroy_pipeline(s_gfx.geomPipeline);
        sg_destroy_shader(s_gfx.geomShader);
        DestroyMeshRegistry();
        sg_destroy_pipeline(s_gfx.capsulePipelineXp);
        sg_destroy_view(s_gfx.capsuleInstViewXp);
        sg_destroy_buffer(s_gfx.capsuleInstBufXp);
        sg_destroy_pipeline(s_gfx.capsulePipeline);
        sg_destroy_shader(s_gfx.capsuleShader);
        sg_destroy_view(s_gfx.capsuleInstView);
        sg_destroy_buffer(s_gfx.capsuleInstBuf);
        sg_destroy_pipeline(s_gfx.spherePipelineXp);
        sg_destroy_view(s_gfx.sphereInstViewXp);
        sg_destroy_buffer(s_gfx.sphereInstBufXp);
        sg_destroy_pipeline(s_gfx.spherePipeline);
        sg_destroy_shader(s_gfx.sphereShader);
        sg_destroy_view(s_gfx.sphereInstView);
        sg_destroy_buffer(s_gfx.sphereInstBuf);
        sg_destroy_pipeline(s_gfx.cubePipelineXp);
        sg_destroy_view(s_gfx.cubeInstViewXp);
        sg_destroy_buffer(s_gfx.cubeInstBufXp);
        sg_destroy_pipeline(s_gfx.cubePipeline);
        sg_destroy_shader(s_gfx.cubeShader);
        sg_destroy_view(s_gfx.cubeInstView);
        sg_destroy_buffer(s_gfx.cubeInstBuf);
        sg_destroy_buffer(s_gfx.ibuf);
        sg_destroy_buffer(s_gfx.vbuf);
        // PORT: the C calls sg_shutdown() here. The C# host (SampleHost.Cleanup) shuts down its Sokol.GUI /
        // NanoVG context on the same sg context and calls sg_shutdown() itself after this returns, and
        // sokol asserts on a second sg_shutdown, so it is left to the host.
        ArenaShutdown(ref s_gfx.cubeArena);
        ArenaShutdown(ref s_gfx.sphereArena);
        ArenaShutdown(ref s_gfx.capsuleArena);
        ArenaShutdown(ref s_gfx.cubeArenaXp);
        ArenaShutdown(ref s_gfx.sphereArenaXp);
        ArenaShutdown(ref s_gfx.capsuleArenaXp);
        s_gfx.cubeBase = null;
        s_gfx.cubeCount = 0;
        s_gfx.sphereBase = null;
        s_gfx.sphereCount = 0;
        s_gfx.capsuleBase = null;
        s_gfx.capsuleCount = 0;
        s_gfx.cubeBaseXp = null;
        s_gfx.cubeCountXp = 0;
        s_gfx.sphereBaseXp = null;
        s_gfx.sphereCountXp = 0;
        s_gfx.capsuleBaseXp = null;
        s_gfx.capsuleCountXp = 0;
    }

    public static int GetRenderErrorCount()
    {
        return s_gfx.errorCount;
    }

    // Reset the per-frame arena and clear all instance counts. Safe to call
    // every frame even if no submissions follow.
    public static void ResetFrameArena()
    {
        ArenaReset(ref s_gfx.cubeArena);
        ArenaReset(ref s_gfx.sphereArena);
        ArenaReset(ref s_gfx.capsuleArena);
        ArenaReset(ref s_gfx.cubeArenaXp);
        ArenaReset(ref s_gfx.sphereArenaXp);
        ArenaReset(ref s_gfx.capsuleArenaXp);
        s_gfx.cubeBase = null;
        s_gfx.cubeCount = 0;
        s_gfx.sphereBase = null;
        s_gfx.sphereCount = 0;
        s_gfx.capsuleBase = null;
        s_gfx.capsuleCount = 0;
        s_gfx.cubeBaseXp = null;
        s_gfx.cubeCountXp = 0;
        s_gfx.sphereBaseXp = null;
        s_gfx.sphereCountXp = 0;
        s_gfx.capsuleBaseXp = null;
        s_gfx.capsuleCountXp = 0;
        ResetFrameForMeshes();
        OverlayResetFrame();
        ResetTextArena();
        HighlightMaskBeginFrame();
    }

    private static void PackTransformRows(in Mat4 transform, Vec4* row0, Vec4* row1, Vec4* row2)
    {
        row0->x = transform.cx.x;
        row0->y = transform.cy.x;
        row0->z = transform.cz.x;
        row0->w = transform.cw.x;
        row1->x = transform.cx.y;
        row1->y = transform.cy.y;
        row1->z = transform.cz.y;
        row1->w = transform.cw.y;
        row2->x = transform.cx.z;
        row2->y = transform.cy.z;
        row2->z = transform.cz.z;
        row2->w = transform.cw.z;
    }

    private static bool IsTransparent(Vec4 baseColor)
    {
        return baseColor.w < 0.99f;
    }

    // Pack the shadow-cast flag into material.z. The shader never reads this
    // (shape FSes only read material.x/.y for metallic/roughness), but the C
    // side reads it back during transparent shadow caster filtering. Using a
    // reserved slot in the existing instance struct keeps the GPU layout
    // unchanged.
    private static float PackShadowCast(TransparentShadowCast s)
    {
        return (s == TRANSPARENT_SHADOW_FULL) ? 1.0f : 0.0f;
    }

    // Append one cube instance into the frame arena. transform places and orients
    // the cube. scale multiplies the unit cube proxy (which spans [-0.5, 0.5]), so
    // scale is the cube's full side lengths. baseColor is linear RGBA (alpha < 1.0
    // routes to the transparent arena, alpha == 1.0 to the opaque arena). metallic
    // and roughness feed the PBR BRDF (clamp to [0,1] at the call site). shadowCast
    // picks whether this instance contributes to the shadow caster pass. Logs and
    // drops on overflow.
    public static void AppendCube(b3Transform transform, b3Vec3 scale, Vec4 baseColor, float metallic, float roughness,
        TransparentShadowCast shadowCast)
    {
        bool transparent = IsTransparent(baseColor);
        ref nuint count = ref (transparent ? ref s_gfx.cubeCountXp : ref s_gfx.cubeCount);
        ref cube_instance_t* @base = ref (transparent ? ref s_gfx.cubeBaseXp : ref s_gfx.cubeBase);
        ref Arena arena = ref (transparent ? ref s_gfx.cubeArenaXp : ref s_gfx.cubeArena);
        nuint capacity = transparent ? (nuint)TRANSPARENT_SHAPE_CAPACITY : (nuint)SHAPE_CAPACITY;
        if (count >= capacity)
        {
            SLog.Error(CFormat.Format("cube%s overflow: dropping (cap=%zu)", transparent ? "(xp)" : "", (ulong)capacity), "box3d");
            return;
        }
        cube_instance_t* inst = (cube_instance_t*)ArenaAlloc(ref arena, (nuint)sizeof(cube_instance_t), INSTANCE_ALIGN);
        if (inst == null)
        {
            return;
        }
        if (count == 0)
        {
            @base = inst;
        }
        count += 1;

        Mat4 m = MakeMat4FromTransform(transform, scale);
        PackTransformRows(in m, &inst->xform_row0, &inst->xform_row1, &inst->xform_row2);
        inst->base_color = baseColor;
        inst->material.x = metallic;
        inst->material.y = roughness;
        inst->material.z = PackShadowCast(shadowCast);
        inst->material.w = 0.0f;
    }

    // Append one sphere instance. transform's rotation drives the surface pattern
    // so spin is visible, its translation is the sphere center. radius is the only
    // scale, given separately so the bounding-cube proxy matches the analytic
    // silhouette. baseColor, metallic, roughness feed the PBR BRDF, the impostor
    // pattern modulates baseColor before lighting. shadowCast as in AppendCube.
    // Logs and drops on overflow.
    public static void AppendSphere(b3Transform transform, float radius, Vec4 baseColor, float metallic, float roughness,
        TransparentShadowCast shadowCast)
    {
        bool transparent = IsTransparent(baseColor);
        ref nuint count = ref (transparent ? ref s_gfx.sphereCountXp : ref s_gfx.sphereCount);
        ref sphere_instance_t* @base = ref (transparent ? ref s_gfx.sphereBaseXp : ref s_gfx.sphereBase);
        ref Arena arena = ref (transparent ? ref s_gfx.sphereArenaXp : ref s_gfx.sphereArena);
        nuint capacity = transparent ? (nuint)TRANSPARENT_SHAPE_CAPACITY : (nuint)SHAPE_CAPACITY;
        if (count >= capacity)
        {
            SLog.Error(CFormat.Format("sphere%s overflow: dropping (cap=%zu)", transparent ? "(xp)" : "", (ulong)capacity), "box3d");
            return;
        }

        sphere_instance_t* inst = (sphere_instance_t*)ArenaAlloc(ref arena, (nuint)sizeof(sphere_instance_t), INSTANCE_ALIGN);
        if (inst == null)
        {
            return;
        }
        if (count == 0)
        {
            @base = inst;
        }
        count += 1;

        Mat4 m = MakeMat4FromTransform(transform, b3Vec3_one);
        PackTransformRows(in m, &inst->xform_row0, &inst->xform_row1, &inst->xform_row2);
        inst->base_color = baseColor;
        inst->prms.x = radius;
        inst->prms.y = 0.0f;
        inst->prms.z = 0.0f;
        inst->prms.w = 0.0f;
        inst->material.x = metallic;
        inst->material.y = roughness;
        inst->material.z = PackShadowCast(shadowCast);
        inst->material.w = 0.0f;
    }

    // Append one capsule instance. transform's rotation places the capsule's local
    // +X axis (the long axis) in world space and drives the surface pattern so
    // all three rotational axes are visible, its translation is the capsule
    // center. halfLength is the distance from center to either cap center along
    // local +X. radius is the cap radius. baseColor, metallic, roughness feed
    // the PBR BRDF, the impostor pattern modulates baseColor before lighting.
    // shadowCast as in AppendCube. Logs and drops on overflow.
    public static void AppendCapsule(b3Transform transform, float halfLength, float radius, Vec4 baseColor, float metallic,
        float roughness, TransparentShadowCast shadowCast)
    {
        bool transparent = IsTransparent(baseColor);
        ref nuint count = ref (transparent ? ref s_gfx.capsuleCountXp : ref s_gfx.capsuleCount);
        ref capsule_instance_t* @base = ref (transparent ? ref s_gfx.capsuleBaseXp : ref s_gfx.capsuleBase);
        ref Arena arena = ref (transparent ? ref s_gfx.capsuleArenaXp : ref s_gfx.capsuleArena);
        nuint capacity = transparent ? (nuint)TRANSPARENT_SHAPE_CAPACITY : (nuint)SHAPE_CAPACITY;
        if (count >= capacity)
        {
            SLog.Error(CFormat.Format("[gfx/error] capsule%s overflow: dropping (cap=%zu)", transparent ? "(xp)" : "", (ulong)capacity),
                "box3d");
            return;
        }
        capsule_instance_t* inst = (capsule_instance_t*)ArenaAlloc(ref arena, (nuint)sizeof(capsule_instance_t), INSTANCE_ALIGN);
        if (inst == null)
        {
            return;
        }
        if (count == 0)
        {
            @base = inst;
        }
        count += 1;

        Mat4 m = MakeMat4FromTransform(transform, b3Vec3_one);
        PackTransformRows(in m, &inst->xform_row0, &inst->xform_row1, &inst->xform_row2);
        inst->base_color = baseColor;
        inst->prms.x = halfLength;
        inst->prms.y = radius;
        inst->prms.z = 0.0f;
        inst->prms.w = 0.0f;
        inst->material.x = metallic;
        inst->material.y = roughness;
        inst->material.z = PackShadowCast(shadowCast);
        inst->material.w = 0.0f;
    }
}
