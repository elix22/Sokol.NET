using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using effekseer_shader_cs_efk;
using static effekseer_shader_cs_efk.Shaders;
using static Sokol.Effekseer;
using static Sokol.SG;

namespace Sokol.Effects
{
    /// <summary>The colour and depth formats of the pass the effects are drawn in.</summary>
    public struct EffekseerPassFormat
    {
        public sg_pixel_format Color, Depth;
        public int Samples;

        /// <summary>The swapchain's (the window).</summary>
        public static EffekseerPassFormat Swapchain
        {
            get
            {
                var d = sg_query_desc().environment.defaults;
                return new EffekseerPassFormat { Color = d.color_format, Depth = d.depth_format, Samples = Math.Max(1, d.sample_count) };
            }
        }
    }

    /// <summary>
    /// Draws the playing effects with sokol_gfx, inside the game's render pass: Effekseer's CPU renderer fills vertex buffers
    /// and one draw description per batch (sprites, ribbons, rings, tracks, models), this class turns them into draws
    /// (shaders/effekseer.glsl). Each renderer is one Effekseer render path (its own camera); most games need one.
    /// <para>
    /// Distortion (heat haze, shock waves) bends what is behind the effect: draw the scene into an image, call
    /// <see cref="DrawBack"/>, draw that image to the screen, then <see cref="DrawFront"/> with it as the background.
    /// Without a background, <see cref="Draw"/> draws everything but the distortion parts.
    /// </para>
    /// </summary>
    public sealed unsafe class EffekseerRenderer : IDisposable
    {
        static readonly List<EffekseerRenderer> s_all = new();
        static int s_nextRenderId;

        public readonly int RenderId;
        /// <summary>Layers 29 and 30 belong to Anim2D's effects (src/Effekseer/Anim2D): drawn in their skeletons' draw order.</summary>
        public const int ReservedLayers = (1 << 29) | (1 << 30);
        /// <summary>Which effect layers this renderer draws (bit n = layer n, see <see cref="EffekseerHandle.SetLayer"/>).</summary>
        public int CullingMask = ~ReservedLayers;
        public EffekseerPassFormat Format = EffekseerPassFormat.Swapchain;

        Matrix4x4 _viewProj;
        Vector3 _cameraFront = -Vector3.UnitZ;
        sg_view _background;
        bool _disposed;

        public EffekseerRenderer()
        {
            RenderId = s_nextRenderId++ % 128;
            s_all.Add(this);
        }

        /// <summary>
        /// Sets the camera (System.Numerics matrices: <paramref name="view"/> world to view, <paramref name="projection"/>
        /// view to clip, right-handed). Effekseer turns billboards to it and sorts by it.
        /// </summary>
        public void SetCamera(in Matrix4x4 view, in Matrix4x4 projection)
        {
            _viewProj = view * projection;
            Matrix4x4.Invert(view, out var inv);
            _cameraFront = Vector3.Normalize(new Vector3(-inv.M31, -inv.M32, -inv.M33));
            if (!EffekseerSystem.IsRunning) return;
            Matrix4x4 v = view, p = projection;
            EffekseerSetCameraMatrix(RenderId, ref v.M11);
            EffekseerSetProjectionMatrix(RenderId, ref p.M11);
            EffekseerSetRenderingCameraCullingMask(RenderId, CullingMask);
        }

        /// <summary>Everything in one go; the distortion parts are left out (they need a background).</summary>
        public void Draw(in Matrix4x4 view, in Matrix4x4 projection)
        {
            SetCamera(view, projection);
            _background = default;
            Run(back: true);
            Run(back: false);
        }

        /// <summary>The effects drawn before the distortion parts (into the scene image).</summary>
        public void DrawBack(in Matrix4x4 view, in Matrix4x4 projection)
        {
            SetCamera(view, projection);
            _background = default;
            Run(back: true);
        }

        /// <summary>The distortion parts and what is drawn after them, bending <paramref name="background"/> (a texture view of
        /// the scene image, the size of the target).</summary>
        public void DrawFront(sg_view background)
        {
            _background = background;
            Run(back: false);
        }

        void Run(bool back)
        {
            if (!EffekseerSystem.IsRunning || _disposed) return;
            // a background handle Effekseer passes back in the distortion draws; without one it leaves them out
            EffekseerSetExternalTexture(RenderId, (int)EffekseerExternalTextureType.EffekseerExternalTextureType_Background,
                                        _background.id != 0 ? (void*)BackgroundHandle : null);
            if (back) EffekseerRenderBack(RenderId); else EffekseerRenderFront(RenderId);
            Shared.Get().DrawFrame(this);
        }

        internal static readonly IntPtr BackgroundHandle = (IntPtr)0x7fff0001;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (EffekseerSystem.IsRunning) EffekseerAddRemovingRenderPath(RenderId);
            s_all.Remove(this);
        }

        internal static void DisposeAll()
        {
            foreach (var r in s_all.ToArray()) r.Dispose();
            Shared.DisposeInstance();
        }

        // ---- the GPU side, shared by every renderer -------------------------------------------------------------------------

        sealed class Shared
        {
            static Shared? s_instance;
            public static Shared Get() => s_instance ??= new Shared();
            public static void DisposeInstance() { s_instance?.Dispose(); s_instance = null; }

            readonly sg_shader[] _shaders = new sg_shader[12];
            readonly Dictionary<long, sg_pipeline> _pipelines = new();
            readonly Dictionary<int, StreamBuffer> _streams = new();
            readonly sg_sampler[] _samplers = new sg_sampler[6];
            sg_buffer _quadIndices;
            int _quadCapacity;
            sg_image _whiteImg, _normalImg;
            sg_view _white, _normal;
            float[] _instances = new float[44 * 64];
            readonly bool _glFlip;

            sealed class StreamBuffer
            {
                public sg_buffer Buffer;
                public int Capacity;
                public int Base;            // this phase's start (bytes)
                public ulong Frame;
                public int Used;
            }

            Shared()
            {
                var be = sg_query_backend();
                _shaders[0] = sg_make_shader(efk_sprite_unlit_shader_desc(be));
                _shaders[1] = sg_make_shader(efk_sprite_lit_shader_desc(be));
                _shaders[2] = sg_make_shader(efk_sprite_dist_shader_desc(be));
                _shaders[3] = sg_make_shader(efk_sprite_adunlit_shader_desc(be));
                _shaders[4] = sg_make_shader(efk_sprite_adlit_shader_desc(be));
                _shaders[5] = sg_make_shader(efk_sprite_addist_shader_desc(be));
                _shaders[6] = sg_make_shader(efk_model_unlit_shader_desc(be));
                _shaders[7] = sg_make_shader(efk_model_lit_shader_desc(be));
                _shaders[8] = sg_make_shader(efk_model_dist_shader_desc(be));
                _shaders[9] = sg_make_shader(efk_model_adunlit_shader_desc(be));
                _shaders[10] = sg_make_shader(efk_model_adlit_shader_desc(be));
                _shaders[11] = sg_make_shader(efk_model_addist_shader_desc(be));
                _glFlip = be == sg_backend.SG_BACKEND_GLCORE || be == sg_backend.SG_BACKEND_GLES3;
                // nearest / linear x repeat / clamp / mirror (the plugin's filter and wrap types)
                for (int f = 0; f < 2; f++)
                    for (int w = 0; w < 3; w++)
                    {
                        var filter = f == 0 ? sg_filter.SG_FILTER_NEAREST : sg_filter.SG_FILTER_LINEAR;
                        var wrap = w == 0 ? sg_wrap.SG_WRAP_REPEAT : w == 1 ? sg_wrap.SG_WRAP_CLAMP_TO_EDGE : sg_wrap.SG_WRAP_MIRRORED_REPEAT;
                        _samplers[f * 3 + w] = sg_make_sampler(new sg_sampler_desc { min_filter = filter, mag_filter = filter, wrap_u = wrap, wrap_v = wrap, label = "efk-sampler" });
                    }
                uint white = 0xffffffff, flat = 0xffff8080;   // RGBA8 little endian: (255,255,255,255), (128,128,255,255)
                _whiteImg = Image1x1(&white, "efk-white"); _white = sg_make_view(new sg_view_desc { texture = { image = _whiteImg } });
                _normalImg = Image1x1(&flat, "efk-flat-normal"); _normal = sg_make_view(new sg_view_desc { texture = { image = _normalImg } });
            }

            static sg_image Image1x1(uint* px, string label)
            {
                var d = new sg_image_desc { width = 1, height = 1, pixel_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8, label = label };
                d.data.mip_levels[0] = new sg_range { ptr = px, size = 4 };
                return sg_make_image(d);
            }

            public void Dispose()
            {
                foreach (var s in _shaders) if (s.id != 0) sg_destroy_shader(s);
                foreach (var p in _pipelines.Values) sg_destroy_pipeline(p);
                foreach (var s in _streams.Values) sg_destroy_buffer(s.Buffer);
                foreach (var s in _samplers) sg_destroy_sampler(s);
                if (_quadIndices.id != 0) sg_destroy_buffer(_quadIndices);
                sg_destroy_view(_white); sg_destroy_view(_normal); sg_destroy_image(_whiteImg); sg_destroy_image(_normalImg);
            }

            // ---- frame ---------------------------------------------------------------------------------------------------

            public void DrawFrame(EffekseerRenderer r)
            {
                int count = GetUnityRenderParameterCount();
                if (count <= 0) return;
                EnsureQuadIndices(EffekseerSystem.MaxSquares);
                // this phase's vertices, one stream buffer a stride (the plugin keeps one buffer a stride)
                int strides = GetUnityStrideBufferCount();
                for (int i = 0; i < strides; i++)
                {
                    var sb = GetUnityStrideBufferParameter(i);
                    if (sb.Size <= 0) continue;
                    var s = Stream(sb.Stride, sb.Size);
                    s.Base = s == null ? -1 : Append(s, sb.Ptr, sb.Size);
                }
                byte* info = (byte*)GetUnityRenderInfoBuffer();
                var rp = new EffekseerRenderParameter();
                for (int i = 0; i < count; i++)
                {
                    GetUnityRenderParameter(&rp, i);
                    if (rp.ElementCount <= 0) continue;
                    if (rp.MaterialType == (int)EffekseerMaterialType.EffekseerMaterialType_Material)
                    {
                        EffekseerSystem.Warn("Effekseer: node materials (.efkmat) are not drawn yet");
                        continue;
                    }
                    bool dist = rp.MaterialType == 2 || rp.MaterialType == 5;
                    if (dist && r._background.id == 0) continue;
                    if (rp.RenderMode == 1) DrawModels(r, in rp, info);
                    else DrawSprites(r, in rp);
                }
            }

            // ---- buffers -----------------------------------------------------------------------------------------------------

            StreamBuffer Stream(int key, int bytes)
            {
                ulong frame = SApp.sapp_frame_count();
                if (!_streams.TryGetValue(key, out var s)) { s = new StreamBuffer(); _streams[key] = s; }
                if (s.Frame != frame) { s.Frame = frame; s.Used = 0; }
                if (s.Buffer.id == 0 || s.Used + bytes > s.Capacity)
                {
                    // a bigger buffer: the old one may still be in this frame's commands, so it is destroyed by sokol later
                    int cap = Math.Max(64 * 1024, s.Capacity);
                    while (cap < s.Used + bytes) cap *= 2;
                    if (s.Buffer.id != 0) sg_destroy_buffer(s.Buffer);
                    s.Buffer = sg_make_buffer(new sg_buffer_desc { size = (nuint)cap, usage = { vertex_buffer = true, stream_update = true }, label = "efk-stream" });
                    s.Capacity = cap;
                    s.Used = 0;
                }
                return s;
            }

            static int Append(StreamBuffer s, void* data, int bytes)
            {
                int off = sg_append_buffer(s.Buffer, new sg_range { ptr = data, size = (nuint)bytes });
                s.Used = off + bytes;
                return off;
            }

            void EnsureQuadIndices(int quads)
            {
                if (_quadCapacity >= quads && _quadIndices.id != 0) return;
                var idx = new uint[quads * 6];
                for (int q = 0; q < quads; q++)
                {
                    uint b = (uint)q * 4;
                    // the plugin's corner order: 2 1 0, 1 2 3
                    idx[q * 6 + 0] = b + 2; idx[q * 6 + 1] = b + 1; idx[q * 6 + 2] = b + 0;
                    idx[q * 6 + 3] = b + 1; idx[q * 6 + 4] = b + 2; idx[q * 6 + 5] = b + 3;
                }
                if (_quadIndices.id != 0) sg_destroy_buffer(_quadIndices);
                fixed (uint* p = idx)
                    _quadIndices = sg_make_buffer(new sg_buffer_desc { usage = { index_buffer = true, immutable = true }, data = new sg_range { ptr = p, size = (nuint)(idx.Length * 4) }, label = "efk-quads" });
                _quadCapacity = quads;
            }

            // ---- pipelines -----------------------------------------------------------------------------------------------------

            sg_pipeline Pipeline(int program, in EffekseerRenderParameter rp, in EffekseerPassFormat fmt, bool model)
            {
                bool hasDepth = fmt.Depth != sg_pixel_format.SG_PIXELFORMAT_NONE;
                int ztest = hasDepth && rp.ZTest != 0 ? 1 : 0, zwrite = hasDepth && rp.ZWrite != 0 ? 1 : 0;
                int cull = model ? Math.Clamp(rp.Culling, 0, 2) : 2;
                int blend = Math.Clamp(rp.Blend, 0, 4);
                long key = (long)program | ((long)blend << 4) | ((long)ztest << 7) | ((long)zwrite << 8) | ((long)cull << 9) | ((long)fmt.Color << 12) | ((long)fmt.Depth << 20) | ((long)fmt.Samples << 28);
                if (_pipelines.TryGetValue(key, out var pip)) return pip;

                var d = new sg_pipeline_desc
                {
                    shader = _shaders[program],
                    primitive_type = sg_primitive_type.SG_PRIMITIVETYPE_TRIANGLES,
                    index_type = sg_index_type.SG_INDEXTYPE_UINT32,
                    cull_mode = cull == 0 ? sg_cull_mode.SG_CULLMODE_BACK : cull == 1 ? sg_cull_mode.SG_CULLMODE_FRONT : sg_cull_mode.SG_CULLMODE_NONE,
                    face_winding = sg_face_winding.SG_FACEWINDING_CCW,
                    sample_count = fmt.Samples,
                    label = "efk-pipeline",
                };
                d.depth.pixel_format = fmt.Depth;
                d.depth.compare = ztest != 0 ? sg_compare_func.SG_COMPAREFUNC_LESS_EQUAL : sg_compare_func.SG_COMPAREFUNC_ALWAYS;
                d.depth.write_enabled = zwrite != 0;
                d.colors[0].pixel_format = fmt.Color;
                var b = new sg_blend_state { enabled = true };
                switch (blend)
                {
                    case 0: b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE; b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ZERO; break;          // opacity
                    case 1: b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_SRC_ALPHA; b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA; break;
                    case 2: b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_SRC_ALPHA; b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE; break;    // add
                    case 3: b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_SRC_ALPHA; b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE;          // subtract
                            b.op_rgb = sg_blend_op.SG_BLENDOP_REVERSE_SUBTRACT; break;
                    case 4: b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ZERO; b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_SRC_COLOR; break;   // multiply
                }
                b.src_factor_alpha = b.src_factor_rgb; b.dst_factor_alpha = b.dst_factor_rgb; b.op_alpha = b.op_rgb;
                d.colors[0].blend = b;

                if (!model)
                {
                    bool lit = program != 0 && program != 3;   // the lit / distortion sprite vertex (76 bytes)
                    d.layout.buffers[0].stride = lit ? 76 : 36;
                    if (!lit)
                    {
                        Attr(ref d, 0, 0, 0, sg_vertex_format.SG_VERTEXFORMAT_FLOAT3);
                        Attr(ref d, 1, 0, 12, sg_vertex_format.SG_VERTEXFORMAT_FLOAT2);
                        Attr(ref d, 2, 0, 20, sg_vertex_format.SG_VERTEXFORMAT_FLOAT4);
                    }
                    else
                    {
                        Attr(ref d, 0, 0, 0, sg_vertex_format.SG_VERTEXFORMAT_FLOAT3);
                        Attr(ref d, 1, 0, 12, sg_vertex_format.SG_VERTEXFORMAT_FLOAT4);
                        Attr(ref d, 2, 0, 28, sg_vertex_format.SG_VERTEXFORMAT_FLOAT3);
                        Attr(ref d, 3, 0, 40, sg_vertex_format.SG_VERTEXFORMAT_FLOAT3);
                        Attr(ref d, 4, 0, 52, sg_vertex_format.SG_VERTEXFORMAT_FLOAT2);
                    }
                    if (program >= 3)
                    {
                        d.layout.buffers[1].stride = sizeof(EffekseerAdvancedVertexParameter);
                        for (int a = 0; a < 6; a++) Attr(ref d, 5 + a, 1, a * 8, sg_vertex_format.SG_VERTEXFORMAT_FLOAT2);
                    }
                }
                else
                {
                    bool advanced = program >= 9;
                    d.layout.buffers[0].stride = EffekseerModel.VertexStride;
                    // all five, used or not (sokol wants continuous attributes; GL warns that the unlit model shaders
                    // dropped the binormal and tangent, which is harmless)
                    for (int a = 0; a < 5; a++) Attr(ref d, a, 0, a * 16, sg_vertex_format.SG_VERTEXFORMAT_FLOAT4);
                    d.layout.buffers[1].stride = (advanced ? 11 : 5) * 16;
                    d.layout.buffers[1].step_func = sg_vertex_step.SG_VERTEXSTEP_PER_INSTANCE;
                    for (int a = 0; a < (advanced ? 11 : 5); a++) Attr(ref d, 5 + a, 1, a * 16, sg_vertex_format.SG_VERTEXFORMAT_FLOAT4);
                }
                pip = sg_make_pipeline(d);
                _pipelines[key] = pip;
                return pip;
            }

            static void Attr(ref sg_pipeline_desc d, int loc, int buffer, int offset, sg_vertex_format f)
                => d.layout.attrs[loc] = new sg_vertex_attr_state { buffer_index = buffer, offset = offset, format = f };

            // ---- uniforms and textures ----------------------------------------------------------------------------------------

            void Uniforms(EffekseerRenderer r, in EffekseerRenderParameter rp)
            {
                var vs = new efk_efk_vs_params_t
                {
                    view_proj = r._viewProj,
                    uv_inversed = new Vector4(0, 1, 0, 0),
                    flipbook1 = new Vector4(rp.FlipbookParams.Enable, rp.FlipbookParams.LoopType, rp.FlipbookParams.DivideX, rp.FlipbookParams.DivideY),
                    flipbook2 = new Vector4(rp.FlipbookParams.OneSizeX, rp.FlipbookParams.OneSizeY, rp.FlipbookParams.OffsetX, rp.FlipbookParams.OffsetY),
                };
                var ld = EffekseerSystem.LightDirection;
                var fs = new efk_efk_fs_params_t
                {
                    light_dir = new Vector4(ld, 0),
                    light_color = EffekseerSystem.LightColor,
                    light_ambient = EffekseerSystem.LightAmbient,
                    fb_param = new Vector4(rp.FlipbookParams.Enable, rp.FlipbookParams.LoopType, 0, 0),
                    uvdist_param = new Vector4(rp.UVDistortionIntensity, rp.BlendUVDistortionIntensity, 0, 1),
                    blend_param = new Vector4(rp.TextureBlendType, 0, 0, 0),
                    camera_front = new Vector4(r._cameraFront, 0),
                    falloff_param = new Vector4(rp.EnableFalloff, rp.FalloffParam.ColorBlendType, rp.FalloffParam.Pow, 0),
                    falloff_begin = V4(rp.FalloffParam.BeginColor[0], rp.FalloffParam.BeginColor[1], rp.FalloffParam.BeginColor[2], rp.FalloffParam.BeginColor[3]),
                    falloff_end = V4(rp.FalloffParam.EndColor[0], rp.FalloffParam.EndColor[1], rp.FalloffParam.EndColor[2], rp.FalloffParam.EndColor[3]),
                    emissive = new Vector4(rp.EmissiveScaling, 0, 0, 0),
                    edge_color = V4(rp.EdgeParams.Color[0], rp.EdgeParams.Color[1], rp.EdgeParams.Color[2], rp.EdgeParams.Color[3]),
                    edge_param = new Vector4(rp.EdgeParams.Threshold, rp.EdgeParams.ColorScaling, 0, 0),
                    dist_scale = new Vector4(rp.DistortionIntensity, 0, 0, 0),
                    uv_inversed_back = _glFlip ? new Vector4(1, -1, 0, 0) : new Vector4(0, 1, 0, 0),
                    misc = Vector4.Zero,
                };
                sg_apply_uniforms(UB_efk_efk_vs_params, new sg_range { ptr = &vs, size = (nuint)sizeof(efk_efk_vs_params_t) });
                sg_apply_uniforms(UB_efk_efk_fs_params, new sg_range { ptr = &fs, size = (nuint)sizeof(efk_efk_fs_params_t) });
            }

            static Vector4 V4(float x, float y, float z, float w) => new(x, y, z, w);

            // the plugin's texture order (ApplyTextures): colour, [background], [normal], [alpha, uv distortion, blend,
            // blend alpha, blend uv distortion]
            void Textures(EffekseerRenderer r, ref sg_bindings b, in EffekseerRenderParameter rp, int material)
            {
                bool dist = material == 2 || material == 5, lit = material == 1 || material == 4, adv = material >= 3;
                int t = 0;
                Bind(ref b, VIEW_efk_color_tex, SMP_efk_color_smp, rp, t++, _white);
                if (dist) { b.views[VIEW_efk_back_tex] = r._background; b.samplers[SMP_efk_back_smp] = _samplers[1 * 3 + 1]; t++; }
                if (lit) Bind(ref b, VIEW_efk_normal_tex, SMP_efk_normal_smp, rp, t++, _normal);
                if (adv)
                {
                    Bind(ref b, VIEW_efk_alpha_tex, SMP_efk_alpha_smp, rp, t++, _white);
                    Bind(ref b, VIEW_efk_uvdist_tex, SMP_efk_uvdist_smp, rp, t++, _normal);
                    Bind(ref b, VIEW_efk_blend_tex, SMP_efk_blend_smp, rp, t++, _white);
                    Bind(ref b, VIEW_efk_blend_alpha_tex, SMP_efk_blend_alpha_smp, rp, t++, _white);
                    Bind(ref b, VIEW_efk_blend_uvdist_tex, SMP_efk_blend_uvdist_smp, rp, t++, _normal);
                }
            }

            void Bind(ref sg_bindings b, int view, int smp, in EffekseerRenderParameter rp, int index, sg_view fallback)
            {
                var tex = EffekseerSystem.TextureOf(rp.GetTexturePtr(index));
                b.views[view] = tex != null ? tex.View : fallback;
                int f = Math.Clamp(rp.TextureFilterTypes[index], 0, 1), w = Math.Clamp(rp.TextureWrapTypes[index], 0, 2);
                b.samplers[smp] = _samplers[f * 3 + w];
            }

            // ---- draws -----------------------------------------------------------------------------------------------------

            void DrawSprites(EffekseerRenderer r, in EffekseerRenderParameter rp)
            {
                if (!_streams.TryGetValue(rp.VertexBufferStride, out var vb) || vb.Base < 0) return;
                int program = Math.Clamp(rp.MaterialType, 0, 5);
                var b = new sg_bindings();
                b.vertex_buffers[0] = vb.Buffer;
                b.vertex_buffer_offsets[0] = vb.Base + rp.VertexBufferOffset;
                if (program >= 3)
                {
                    if (!_streams.TryGetValue(sizeof(EffekseerAdvancedVertexParameter), out var ab) || ab.Base < 0) return;
                    b.vertex_buffers[1] = ab.Buffer;
                    b.vertex_buffer_offsets[1] = ab.Base + rp.AdvancedBufferOffset;
                }
                b.index_buffer = _quadIndices;
                Textures(r, ref b, rp, program);
                sg_apply_pipeline(Pipeline(program, rp, r.Format, model: false));
                sg_apply_bindings(b);
                Uniforms(r, rp);
                int quads = Math.Min(rp.ElementCount, _quadCapacity);
                sg_draw(0, (uint)(quads * 6), 1);
            }

            void DrawModels(EffekseerRenderer r, in EffekseerRenderParameter rp, byte* info)
            {
                var model = EffekseerSystem.ModelOf((IntPtr)rp.ModelPtr);
                if (model == null || model.Frames.Count == 0 || model.Vertices.id == 0) return;
                int material = Math.Clamp(rp.MaterialType, 0, 5);
                bool advanced = material >= 3;
                int floats = advanced ? 44 : 20;
                var p1 = (EffekseerModelParameter1*)(info + rp.VertexBufferOffset);
                var p2 = (EffekseerModelParameter2*)(info + rp.AdvancedBufferOffset);
                int count = rp.ElementCount, at = 0;
                if (_instances.Length < count * floats) _instances = new float[Math.Max(count * floats, _instances.Length * 2)];
                var pip = Pipeline(6 + material, rp, r.Format, model: true);
                while (at < count)
                {
                    // consecutive instances on the same frame of an animated model share a draw
                    int frame = FrameOf(p1[at].Time, model.Frames.Count), n = 1;
                    while (at + n < count && FrameOf(p1[at + n].Time, model.Frames.Count) == frame) n++;
                    fixed (float* dst = _instances)
                    {
                        for (int k = 0; k < n; k++) Pack(dst + k * floats, ref p1[at + k], ref p2[at + k], advanced);
                        var s = Stream(-floats, n * floats * 4);
                        int off = Append(s, dst, n * floats * 4);
                        var (vfirst, ifirst, icount) = model.Frames[frame];
                        var b = new sg_bindings();
                        b.vertex_buffers[0] = model.Vertices;
                        b.vertex_buffer_offsets[0] = vfirst * EffekseerModel.VertexStride;
                        b.vertex_buffers[1] = s.Buffer;
                        b.vertex_buffer_offsets[1] = off;
                        b.index_buffer = model.Indices;
                        Textures(r, ref b, rp, material);
                        sg_apply_pipeline(pip);
                        sg_apply_bindings(b);
                        Uniforms(r, rp);
                        sg_draw((uint)ifirst, (uint)icount, (uint)n);
                    }
                    at += n;
                }
            }

            static int FrameOf(int time, int frames) { int f = time % frames; return f < 0 ? f + frames : f; }

            // the instance record of the model shaders: the matrix's first three columns (Effekseer's matrices take row
            // vectors: world = (pos, 1) * M, so column c gives world component c), uv rect, colour [, advanced rects, flipbook]
            static void Pack(float* d, ref EffekseerModelParameter1 a, ref EffekseerModelParameter2 b, bool advanced)
            {
                for (int c = 0; c < 3; c++)
                {
                    d[c * 4 + 0] = a.Matrix[0 * 4 + c];
                    d[c * 4 + 1] = a.Matrix[1 * 4 + c];
                    d[c * 4 + 2] = a.Matrix[2 * 4 + c];
                    d[c * 4 + 3] = a.Matrix[3 * 4 + c];
                }
                for (int i = 0; i < 4; i++) { d[12 + i] = a.UV[i]; d[16 + i] = a.VColor[i]; }
                if (!advanced) return;
                for (int i = 0; i < 4; i++)
                {
                    d[20 + i] = b.AlphaUV[i]; d[24 + i] = b.DistortionUV[i]; d[28 + i] = b.BlendUV[i];
                    d[32 + i] = b.BlendAlphaUV[i]; d[36 + i] = b.BlendDistortionUV[i];
                }
                d[40] = b.FlipbookIndexAndNextRate; d[41] = b.AlphaThreshold; d[42] = 0; d[43] = 0;
            }
        }
    }
}
