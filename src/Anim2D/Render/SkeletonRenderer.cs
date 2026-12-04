using System;
using System.Collections.Generic;
using System.Numerics;
using Sokol;
using static Sokol.SG;
using static Sokol.SGlue;
using static skeleton_shader_cs_a2d.Shaders;

namespace Anim2D.Render
{
    /// <summary>Colour format, depth format and sample count of the pass the renderer draws into.</summary>
    public struct PassFormat
    {
        public sg_pixel_format Color, Depth;
        public int Samples;

        /// <summary>The swapchain as the app set it up.</summary>
        public static PassFormat Swapchain()
        {
            var sc = sglue_swapchain();
            return new PassFormat { Color = sc.color_format, Depth = sc.depth_format, Samples = sc.sample_count };
        }
    }

    /// <summary>
    /// Draws skeletons with Sokol: indexed, textured, premultiplied alpha, two-colour tint, normal, additive, multiply
    /// and screen blending. It draws inside the pass the game has open and clears nothing:
    /// <code>
    ///   renderer.Begin(viewProjection);
    ///   renderer.Draw(skeleton);
    ///   renderer.End();
    /// </code>
    /// Must be used on the thread that owns the Sokol graphics context.
    /// </summary>
    public sealed unsafe class SkeletonRenderer : IDisposable
    {
        readonly PassFormat _format;
        readonly DrawList _list = new() { StaticShapes = true };

        /// <summary>
        /// Unchanged vector shapes are kept on the GPU (one buffer per <see cref="StaticBlock"/>, made once) and drawn with
        /// their bone's transform, so a moving prop costs no vertex work. On by default.
        /// </summary>
        public bool KeepShapesOnGpu { get => _list.StaticShapes; set => _list.StaticShapes = value; }

        // the static blocks with GPU buffers, shared by all renderers (one sokol context); freed when not drawn for a while
        static readonly List<StaticBlock> LiveBlocks = new();
        static readonly List<StaticBlock> Stale = new();
        const int StaleFrames = 180;
        sg_shader _shader;
        readonly Dictionary<(BlendState, bool), sg_pipeline> _pipelines = new();
        sg_buffer _vbuf, _ibuf;
        int _vcap = 16384, _icap = 24576;
        bool _grow;
        sg_sampler _linear, _nearest;
        sg_image _whiteImg;
        sg_view _whiteView;
        Matrix4x4 _viewProj;
        bool _inBatch;

        /// <summary>When true, skeletons are depth-tested against what is already drawn (depth is not written).</summary>
        public bool DepthTest;

        /// <summary>Draw calls made by the last <see cref="End"/>.</summary>
        public int LastDrawCalls { get; private set; }

        public SkeletonRenderer() : this(PassFormat.Swapchain()) { }

        public SkeletonRenderer(PassFormat format)
        {
            _format = format;
            _shader = sg_make_shader(a2d_skel_shader_desc(sg_query_backend()));
            MakeBuffers();
            _linear = MakeSampler(sg_filter.SG_FILTER_LINEAR);
            _nearest = MakeSampler(sg_filter.SG_FILTER_NEAREST);
            uint white = 0xFFFFFFFFu;
            _whiteImg = sg_make_image(new sg_image_desc
            {
                width = 1, height = 1, pixel_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8,
                data = { mip_levels = { [0] = new sg_range { ptr = &white, size = 4 } } }, label = "a2d-white",
            });
            _whiteView = sg_make_view(new sg_view_desc { texture = { image = _whiteImg }, label = "a2d-white-view" });
        }

        static sg_sampler MakeSampler(sg_filter f) => sg_make_sampler(new sg_sampler_desc
        {
            min_filter = f, mag_filter = f,
            wrap_u = sg_wrap.SG_WRAP_CLAMP_TO_EDGE, wrap_v = sg_wrap.SG_WRAP_CLAMP_TO_EDGE,
            label = "a2d-sampler",
        });

        void MakeBuffers()
        {
            _vbuf = sg_make_buffer(new sg_buffer_desc
            {
                size = (nuint)(_vcap * sizeof(DrawVertex)),
                usage = { vertex_buffer = true, stream_update = true },
                label = "a2d-vertices",
            });
            _ibuf = sg_make_buffer(new sg_buffer_desc
            {
                size = (nuint)(_icap * sizeof(ushort)),
                usage = { index_buffer = true, stream_update = true },
                label = "a2d-indices",
            });
        }

        sg_pipeline Pipeline(BlendState blend, bool depth)
        {
            if (_pipelines.TryGetValue((blend, depth), out var pip)) return pip;
            var desc = new sg_pipeline_desc
            {
                shader = _shader,
                primitive_type = sg_primitive_type.SG_PRIMITIVETYPE_TRIANGLES,
                index_type = sg_index_type.SG_INDEXTYPE_UINT16,
                cull_mode = sg_cull_mode.SG_CULLMODE_NONE,
                sample_count = _format.Samples,
                label = "a2d-skeleton",
            };
            desc.depth.pixel_format = _format.Depth;
            desc.depth.compare = depth ? sg_compare_func.SG_COMPAREFUNC_LESS_EQUAL : sg_compare_func.SG_COMPAREFUNC_ALWAYS;
            desc.depth.write_enabled = false;
            desc.colors[0].pixel_format = _format.Color;
            var b = new sg_blend_state
            {
                enabled = true,
                src_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ONE,
                dst_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
            };
            switch (blend)
            {
                case BlendState.Multiply:
                    b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_DST_COLOR;
                    b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
                    break;
                case BlendState.Screen:
                    b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE;
                    b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE_MINUS_SRC_COLOR;
                    break;
                default:
                    b.src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE;
                    b.dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
                    break;
            }
            desc.colors[0].blend = b;
            desc.layout.buffers[0].stride = sizeof(DrawVertex);
            desc.layout.attrs[ATTR_a2d_skel_pos] = new sg_vertex_attr_state { offset = 0, format = sg_vertex_format.SG_VERTEXFORMAT_FLOAT2 };
            desc.layout.attrs[ATTR_a2d_skel_uv] = new sg_vertex_attr_state { offset = 8, format = sg_vertex_format.SG_VERTEXFORMAT_FLOAT2 };
            desc.layout.attrs[ATTR_a2d_skel_light] = new sg_vertex_attr_state { offset = 16, format = sg_vertex_format.SG_VERTEXFORMAT_UBYTE4N };
            desc.layout.attrs[ATTR_a2d_skel_dark] = new sg_vertex_attr_state { offset = 20, format = sg_vertex_format.SG_VERTEXFORMAT_UBYTE4N };
            pip = sg_make_pipeline(desc);
            _pipelines[(blend, depth)] = pip;
            return pip;
        }

        /// <summary>Starts a batch drawn with <paramref name="viewProjection"/> (world units to clip space).</summary>
        public void Begin(in Matrix4x4 viewProjection) => Begin(viewProjection, SApp.sapp_widthf(), SApp.sapp_heightf());

        /// <summary>
        /// Starts a batch drawn through <paramref name="viewProjection"/> into a viewport of this many pixels (the window's
        /// by default): shape detail is sized for it. In a 3D scene pass <c>model * view * projection</c> (see
        /// <see cref="Placement"/>); with a perspective projection detail follows each part's distance.
        /// </summary>
        public void Begin(in Matrix4x4 viewProjection, float viewportWidth, float viewportHeight)
        {
            if (_inBatch) throw new InvalidOperationException("Begin called twice without End");
            _inBatch = true;
            _viewProj = viewProjection;
            _list.Clear();
            // Screen pixels per world unit, for vector shapes' curve detail and smooth edges (x axis of the view); a
            // perspective view (a skeleton in a 3D scene) has them measured at each bone instead.
            float sx = MathF.Sqrt(viewProjection.M11 * viewProjection.M11 + viewProjection.M12 * viewProjection.M12);
            _list.PixelsPerUnit = MathF.Max(sx * viewportWidth * 0.5f, 1e-3f);
            _list.SetProjection(viewProjection, viewportWidth * 0.5f, viewportHeight * 0.5f);
            // perspective: w varies over the skeleton's plane, or is the same everywhere but not 1 (its plane square on to the
            // camera, w its distance); an orthographic view keeps w = 1
            bool perspective = viewProjection.M14 != 0 || viewProjection.M24 != 0 || MathF.Abs(viewProjection.M44 - 1) > 1e-6f;
            if (perspective) PerspectiveView(viewProjection);
            // What the view shows, in world units (clip space -1..1 back through the view): off-screen attachments are skipped.
            else if (Matrix4x4.Invert(viewProjection, out var inv))
            {
                var a = Vector4.Transform(new Vector4(-1, -1, 0, 1), inv); var b = Vector4.Transform(new Vector4(1, 1, 0, 1), inv);
                var c = Vector4.Transform(new Vector4(-1, 1, 0, 1), inv); var d = Vector4.Transform(new Vector4(1, -1, 0, 1), inv);
                float margin = 4f / _list.PixelsPerUnit;   // the smooth edge reaches a little out
                _list.SetView(MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X)) - margin, MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y)) - margin,
                              MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X)) + margin, MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y)) + margin);
            }
            else _list.ClearView();
            if (_grow)
            {
                _grow = false;
                sg_destroy_buffer(_vbuf); sg_destroy_buffer(_ibuf);
                MakeBuffers();
            }
        }

        /// <summary>
        /// A perspective view: what the skeleton's plane (z = 0) shows is where the rays through the screen's corners meet
        /// it. A plane seen edge-on or from behind (a ray that misses it in front of the eye): nothing is culled.
        /// </summary>
        void PerspectiveView(in Matrix4x4 viewProjection)
        {
            if (!Matrix4x4.Invert(viewProjection, out var inv)) { _list.ClearView(); return; }
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                float nx = (k & 1) == 0 ? -1 : 1, ny = (k & 2) == 0 ? -1 : 1;
                var a = Vector4.Transform(new Vector4(nx, ny, 0, 1), inv); var b = Vector4.Transform(new Vector4(nx, ny, 0.5f, 1), inv);
                if (MathF.Abs(a.W) < 1e-9f || MathF.Abs(b.W) < 1e-9f) { _list.ClearView(); return; }
                var p = new Vector3(a.X, a.Y, a.Z) / a.W; var q = new Vector3(b.X, b.Y, b.Z) / b.W;
                float dz = q.Z - p.Z;
                if (MathF.Abs(dz) < 1e-9f) { _list.ClearView(); return; }
                var hit = p + (q - p) * (-p.Z / dz);
                // in front of the eye?
                if (Vector4.Transform(new Vector4(hit.X, hit.Y, 0, 1), viewProjection).W <= 0) { _list.ClearView(); return; }
                x0 = MathF.Min(x0, hit.X); x1 = MathF.Max(x1, hit.X); y0 = MathF.Min(y0, hit.Y); y1 = MathF.Max(y1, hit.Y);
            }
            float mx = (x1 - x0) * 0.02f, my = (y1 - y0) * 0.02f;      // the smooth edges reach a little out
            _list.SetView(x0 - mx, y0 - my, x1 + mx, y1 + my);
        }

        /// <summary>Adds a skeleton to the batch. Its world transforms must be up to date.</summary>
        public void Draw(SkeletonInstance skeleton)
        {
            if (!_inBatch) throw new InvalidOperationException("Draw called outside Begin/End");
            _list.Add(skeleton);
        }

        /// <summary>Adds a prepared draw list to the batch.</summary>
        public DrawList Batch => _list;

        /// <summary>Uploads the batch and issues its draw calls into the open pass.</summary>
        public void End()
        {
            if (!_inBatch) throw new InvalidOperationException("End called without Begin");
            _inBatch = false;
            LastDrawCalls = 0;
            long frame = (long)SApp.sapp_frame_count();
            if (frame % 60 == 0) FreeStale(frame);
            if (_list.Runs.Count == 0) return;
            // The gradient ramps of vector shapes: uploaded again when a new gradient was made.
            if (PageTextures.RampVersion != GradientRamps.Version)
            {
                PageTextures.LoadRgba8(GradientRamps.Page, GradientRamps.Pixels, GradientRamps.Width, GradientRamps.Height, premultiplied: true);
                PageTextures.RampVersion = GradientRamps.Version;
            }

            int vbytes = _list.VertexCount * sizeof(DrawVertex), ibytes = _list.IndexCount * sizeof(ushort);
            if (vbytes > 0 && (sg_query_buffer_will_overflow(_vbuf, (nuint)vbytes) || sg_query_buffer_will_overflow(_ibuf, (nuint)ibytes)))
            {
                // Too much for this frame's buffers: grow them before the next batch and skip this one.
                while (_vcap * sizeof(DrawVertex) < vbytes * 2) _vcap *= 2;
                while (_icap * sizeof(ushort) < ibytes * 2) _icap *= 2;
                _grow = true;
                return;
            }

            int voff = 0, ioff = 0;
            if (vbytes > 0)
            {
                fixed (DrawVertex* v = _list.Vertices) voff = sg_append_buffer(_vbuf, new sg_range { ptr = v, size = (nuint)vbytes });
                fixed (ushort* ix = _list.Indices) ioff = sg_append_buffer(_ibuf, new sg_range { ptr = ix, size = (nuint)ibytes });
            }

            var vp = _viewProj;
            sg_pipeline current = default;
            bool viewOnly = false;      // the uniforms hold the plain view (not a block's transform with it)
            var runs = _list.RunSpan;
            for (int ri = 0; ri < runs.Length; ri++)
            {
                ref readonly var run = ref runs[ri];
                var pip = Pipeline(run.Blend, DepthTest);
                if (pip.id != current.id) { sg_apply_pipeline(pip); current = pip; viewOnly = false; }
                if (run.Block is { } block)
                {
                    // a static block: its GPU copy (made once), moved by the bone transform in front of the view
                    if (block.GpuVertices == 0) Upload(block);
                    block.LastDrawn = frame;
                    var model = new Matrix4x4(run.A, run.C, 0, 0, run.B, run.D, 0, 0, 0, 0, 1, 0, run.X, run.Y, 0, 1);
                    var mvp = model * vp;
                    sg_apply_uniforms(UB_a2d_skel_params, new sg_range { ptr = &mvp, size = (nuint)sizeof(Matrix4x4) });
                    viewOnly = false;
                    var sb = new sg_bindings();
                    sb.vertex_buffers[0] = new sg_buffer { id = block.GpuVertices };
                    sb.index_buffer = new sg_buffer { id = block.GpuIndices };
                    sb.views[VIEW_a2d_skel_tex] = GradientRamps.Page.RendererHandle != 0 ? new sg_view { id = GradientRamps.Page.RendererHandle } : _whiteView;
                    sb.samplers[SMP_a2d_skel_smp] = _linear;
                    sg_apply_bindings(sb);
                    sg_draw(0, (uint)block.Indices.Length, 1);
                    LastDrawCalls++;
                    continue;
                }
                if (!viewOnly)
                {
                    sg_apply_uniforms(UB_a2d_skel_params, new sg_range { ptr = &vp, size = (nuint)sizeof(Matrix4x4) });
                    viewOnly = true;
                }
                var bind = new sg_bindings();
                bind.vertex_buffers[0] = _vbuf;
                bind.vertex_buffer_offsets[0] = voff + run.VertexStart * sizeof(DrawVertex);
                bind.index_buffer = _ibuf;
                bind.index_buffer_offset = ioff;
                var page = run.Page;
                bind.views[VIEW_a2d_skel_tex] = page != null && page.RendererHandle != 0 ? new sg_view { id = page.RendererHandle } : _whiteView;
                bind.samplers[SMP_a2d_skel_smp] = page == null || page.Linear ? _linear : _nearest;
                sg_apply_bindings(bind);
                sg_draw((uint)run.IndexStart, (uint)run.IndexCount, 1);
                LastDrawCalls++;
            }
        }

        static void Upload(StaticBlock block)
        {
            fixed (DrawVertex* v = block.Vertices)
                block.GpuVertices = sg_make_buffer(new sg_buffer_desc
                {
                    usage = { vertex_buffer = true, immutable = true },
                    data = new sg_range { ptr = v, size = (nuint)(block.Vertices.Length * sizeof(DrawVertex)) },
                    label = "a2d-static-vertices",
                }).id;
            fixed (ushort* ix = block.Indices)
                block.GpuIndices = sg_make_buffer(new sg_buffer_desc
                {
                    usage = { index_buffer = true, immutable = true },
                    data = new sg_range { ptr = ix, size = (nuint)(block.Indices.Length * sizeof(ushort)) },
                    label = "a2d-static-indices",
                }).id;
            LiveBlocks.Add(block);
        }

        /// <summary>GPU copies of blocks not drawn for a while are freed (made again if drawn again).</summary>
        static void FreeStale(long frame)
        {
            Stale.Clear();
            for (int i = 0; i < LiveBlocks.Count; i++) if (frame - LiveBlocks[i].LastDrawn > StaleFrames) Stale.Add(LiveBlocks[i]);
            for (int i = 0; i < Stale.Count; i++) Free(Stale[i]);
        }

        static void Free(StaticBlock b)
        {
            sg_destroy_buffer(new sg_buffer { id = b.GpuVertices });
            sg_destroy_buffer(new sg_buffer { id = b.GpuIndices });
            b.GpuVertices = b.GpuIndices = 0;
            LiveBlocks.Remove(b);
        }

        /// <summary>Frees every static block's GPU copy (they are made again when drawn).</summary>
        public static void FreeStaticBlocks()
        {
            while (LiveBlocks.Count > 0) Free(LiveBlocks[^1]);
        }

        public void Dispose()
        {
            FreeStaticBlocks();
            foreach (var p in _pipelines.Values) sg_destroy_pipeline(p);
            _pipelines.Clear();
            sg_destroy_buffer(_vbuf); sg_destroy_buffer(_ibuf);
            sg_destroy_sampler(_linear); sg_destroy_sampler(_nearest);
            sg_destroy_view(_whiteView); sg_destroy_image(_whiteImg);
            sg_destroy_shader(_shader);
        }
    }

    /// <summary>Loads texture page images into Sokol textures and frees them.</summary>
    public static unsafe class PageTextures
    {
        /// <summary>
        /// Decodes a PNG or JPEG for <paramref name="page"/> and makes its texture. Images not marked premultiplied are
        /// premultiplied here, because the renderer always expects premultiplied textures.
        /// </summary>
        public static void Load(TexturePage page, ReadOnlySpan<byte> encoded)
        {
            int w = 0, h = 0, ch = 0;
            byte* px = StbImage.stbi_load_csharp(in encoded[0], encoded.Length, ref w, ref h, ref ch, 4);
            if (px == null) throw new InvalidOperationException($"cannot decode '{page.ImagePath}': {StbImage.stbi_failure_reason_csharp()}");
            try { LoadRgba8(page, new ReadOnlySpan<byte>(px, w * h * 4), w, h, page.Premultiplied); }
            finally { StbImage.stbi_image_free_csharp(px); }
        }

        /// <summary>Makes the texture for <paramref name="page"/> from RGBA8 pixels, top row first.</summary>
        public static void LoadRgba8(TexturePage page, ReadOnlySpan<byte> rgba, int width, int height, bool premultiplied)
        {
            if (rgba.Length < width * height * 4) throw new ArgumentException("not enough pixels", nameof(rgba));
            Unload(page);
            byte[]? copy = null;
            if (!premultiplied)
            {
                copy = rgba.Slice(0, width * height * 4).ToArray();
                for (int i = 0; i < copy.Length; i += 4)
                {
                    int a = copy[i + 3];
                    copy[i] = (byte)((copy[i] * a + 127) / 255);
                    copy[i + 1] = (byte)((copy[i + 1] * a + 127) / 255);
                    copy[i + 2] = (byte)((copy[i + 2] * a + 127) / 255);
                }
                rgba = copy;
            }
            sg_image img;
            fixed (byte* p = rgba)
            {
                img = sg_make_image(new sg_image_desc
                {
                    width = width, height = height, pixel_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8,
                    data = { mip_levels = { [0] = new sg_range { ptr = p, size = (nuint)(width * height * 4) } } },
                    label = "a2d-page",
                });
            }
            var view = sg_make_view(new sg_view_desc { texture = { image = img }, label = "a2d-page-view" });
            page.Width = width; page.Height = height;
            page.Premultiplied = true;
            page.RendererHandle = view.id;
            _images[view.id] = img;
        }

        static readonly Dictionary<uint, sg_image> _images = new();
        /// <summary>The version of <see cref="GradientRamps"/> on the GPU (shared by every renderer of the app).</summary>
        internal static int RampVersion;

        public static void Unload(TexturePage page)
        {
            if (page.RendererHandle == 0) return;
            if (_images.Remove(page.RendererHandle, out var img))
            {
                sg_destroy_view(new sg_view { id = page.RendererHandle });
                sg_destroy_image(img);
            }
            page.RendererHandle = 0;
        }
    }
}
