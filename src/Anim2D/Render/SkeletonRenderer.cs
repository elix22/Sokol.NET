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
    /// Slots with the other blend modes (overlay, darken, ... luminosity) are drawn through layers: call
    /// <see cref="Prepare"/> after the Draw calls and before the game's pass begins (it renders the batch into the
    /// renderer's own canvas, one layer pass per such slot); <see cref="End"/> then draws that canvas. Without Prepare
    /// those slots are drawn with normal blending. The modes combine with what the batch drew under them (not with the
    /// game's own picture).
    /// Must be used on the thread that owns the Sokol graphics context.
    /// </summary>
    /// <summary>Draws a playing particle effect (the <see cref="IParticleEffectHost"/>'s object) into the open pass.</summary>
    public interface IParticleEffectDrawer
    {
        /// <param name="viewProjection">World to clip space, as the skeleton's triangles use.</param>
        /// <param name="format">The open pass's formats (pipelines must match them).</param>
        void Draw(object effect, in System.Numerics.Matrix4x4 viewProjection, in PassFormat format);
    }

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
        readonly Dictionary<(BlendState, bool, bool), sg_pipeline> _pipelines = new();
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

        /// <summary>
        /// Where the viewport the batch is drawn into starts in the framebuffer (pixels, top left): for layout clipping
        /// (scissor rectangles). 0, 0 for a full-window viewport.
        /// </summary>
        public int ViewportX, ViewportY;
        /// <summary>
        /// The scissor the game has in force (pixels, top left; width 0: the viewport): layout clips are cut to it, and it is
        /// put back after a clipped run.
        /// </summary>
        public int ScissorX, ScissorY, ScissorW, ScissorH;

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

        /// <param name="canvas">For the renderer's own canvas (layers): RGBA8, no depth, one sample.</param>
        sg_pipeline Pipeline(BlendState blend, bool depth, bool canvas = false)
        {
            if (canvas) depth = false;
            if (_pipelines.TryGetValue((blend, depth, canvas), out var pip)) return pip;
            var desc = new sg_pipeline_desc
            {
                shader = _shader,
                primitive_type = sg_primitive_type.SG_PRIMITIVETYPE_TRIANGLES,
                index_type = sg_index_type.SG_INDEXTYPE_UINT16,
                cull_mode = sg_cull_mode.SG_CULLMODE_NONE,
                sample_count = canvas ? 1 : _format.Samples,
                label = "a2d-skeleton",
            };
            desc.depth.pixel_format = canvas ? sg_pixel_format.SG_PIXELFORMAT_NONE : _format.Depth;
            desc.depth.compare = depth ? sg_compare_func.SG_COMPAREFUNC_LESS_EQUAL : sg_compare_func.SG_COMPAREFUNC_ALWAYS;
            desc.depth.write_enabled = false;
            desc.colors[0].pixel_format = canvas ? sg_pixel_format.SG_PIXELFORMAT_RGBA8 : _format.Color;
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
            _pipelines[(blend, depth, canvas)] = pip;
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
            _vpW = viewportWidth; _vpH = viewportHeight;
            _layered = _uploaded = _glowMade = false;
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

        /// <summary>Uploads the batch and issues its draw calls into the open pass (or the canvas <see cref="Prepare"/> made).</summary>
        public void End()
        {
            if (!_inBatch) throw new InvalidOperationException("End called without Begin");
            _inBatch = false;
            LastDrawCalls = 0;
            long frame = (long)SApp.sapp_frame_count();
            if (frame % 60 == 0) FreeStale(frame);
            if (_layered)
            {
                // the batch is in the canvas already: one picture over the viewport
                _layered = false;
                DrawCanvas();
                return;
            }
            if (_list.Runs.Count == 0) return;
            if (!UploadBatch()) return;
            DrawRuns(0, _list.RunSpan.Length, canvas: false, frame);
            if (_glowMade)
            {
                // the glow Prepare made (a batch without layers): added over the batch in the game's pass
                _glowMade = false;
                var (bx, by, bw, bh) = BaseScissor(false);
                int gx0 = Math.Max(bx, ViewportX + _glowBox.x), gy0 = Math.Max(by, ViewportY + _glowBox.y);
                int gx1 = Math.Min(bx + bw, ViewportX + _glowBox.x + _glowBox.w), gy1 = Math.Min(by + bh, ViewportY + _glowBox.y + _glowBox.h);
                if (gx1 > gx0 && gy1 > gy0)
                {
                    sg_apply_scissor_rect(gx0, gy0, gx1 - gx0, gy1 - gy0, true);
                    Pass(_glowA, _glowFinalPip, _linear, new Vector4(_glowGain, 2, _glowStep.X, _glowStep.Y), new Vector4(1, 1, 0, 0), new Vector4(0, 0, 1, 1));
                    RestoreScissor(false);
                }
            }
        }

        /// <summary>
        /// Drops the batch begun (and perhaps prepared) without drawing anything: the next <see cref="Begin"/> starts afresh.
        /// For a batch prepared for a pass that is never drawn.
        /// </summary>
        public void Cancel()
        {
            _inBatch = false;
            _layered = _glowMade = false;
        }

        /// <summary>
        /// Draws the batch into the renderer's own canvas when it has slots drawn through layers (blend modes past screen):
        /// call it after the Draw calls and outside any pass; <see cref="End"/> then draws the canvas into the game's pass.
        /// Does nothing (End draws as usual) when the batch has no such slot.
        /// </summary>
        public void Prepare()
        {
            if (!_inBatch) throw new InvalidOperationException("Prepare called outside Begin/End");
            LayerRounds = 0; GlowPasses = 0;
            if (_layered || _glowMade || !_list.HasLayers || !UploadBatch()) return;
            long frame = (long)SApp.sapp_frame_count();
            int w = Math.Max(1, (int)MathF.Round(_vpW)), h = Math.Max(1, (int)MathF.Round(_vpH));
            if (!HasBlendLayers())
            {
                // only glow: the batch is drawn straight into the game's pass by End, the glow made now and added after it
                EnsurePipelines();
                _glowMade = MakeGlow(w, h, frame);
                return;
            }
            EnsureCanvas(w, h);
            var runs = _list.RunSpan;
            int ri = 0;
            BeginCanvas(_canvasA, true);
            while (ri < runs.Length)
            {
                if (runs[ri].Layer == SlotBlend.Normal)
                {
                    int to = ri;
                    while (to < runs.Length && runs[to].Layer == SlotBlend.Normal) to++;
                    DrawRuns(ri, to, canvas: true, frame);
                    ri = to;
                    continue;
                }
                // The layered slots that follow one another, each with its pixel box (off-screen ones left out).
                _pending.Clear();
                int next = ri;
                while (next < runs.Length && runs[next].Layer != SlotBlend.Normal)
                {
                    int key = runs[next].LayerKey, end = next;
                    while (end < runs.Length && runs[end].LayerKey == key) end++;
                    if (PixelBox(next, end, w, h, out int bx, out int by, out int bw, out int bh))
                        _pending.Add(new LayerBox { From = next, To = end, Mode = runs[next].Layer, X = bx, Y = by, W = bw, H = bh });
                    next = end;
                }
                // Done in rounds of three passes (a tiled GPU loads and stores a whole target each pass, whatever the
                // scissor): a slot joins a round unless it overlaps a slot of the round or one held back before it (those
                // must be combined first). Per round: the boxes of the canvas copied into a small target (the backdrops),
                // the slots drawn alone into another (the layer), both the size of the round's box; then each slot
                // combined back into the canvas by its mode, only in its box.
                while (_pending.Count > 0)
                {
                    _round.Clear(); _held.Clear();
                    for (int k = 0; k < _pending.Count; k++)
                    {
                        var c = _pending[k];
                        if (Overlaps(c, _round) || Overlaps(c, _held)) _held.Add(c); else _round.Add(c);
                    }
                    _pending.Clear(); _pending.AddRange(_held);
                    int ux = int.MaxValue, uy = int.MaxValue, ux1 = 0, uy1 = 0;
                    for (int k = 0; k < _round.Count; k++)
                    {
                        var o = _round[k];
                        ux = Math.Min(ux, o.X); uy = Math.Min(uy, o.Y); ux1 = Math.Max(ux1, o.X + o.W); uy1 = Math.Max(uy1, o.Y + o.H);
                    }
                    var (back, layer) = Small(ux1 - ux, uy1 - uy);
                    int tw = back.W, th = back.H;
                    // canvas clip space to the small targets' clip space (their top left at ux, uy)
                    float ax = w / (float)tw, bxo = (w - 2f * ux) / tw - 1, ay = h / (float)th, byo = 1 - (h - 2f * uy) / th;
                    var toSmall = new Matrix4x4(ax, 0, 0, 0, 0, ay, 0, 0, 0, 0, 1, 0, bxo, byo, 0, 1);
                    LayerRounds++;
                    sg_end_pass();
                    BeginCanvas(back.C, false, dontCare: true);
                    for (int k = 0; k < _round.Count; k++)
                    {
                        var o = _round[k];
                        sg_apply_scissor_rect(o.X - ux, o.Y - uy, o.W, o.H, true);
                        Combine(_canvasA, _canvasA, 0, copy: true, final: false, new Vector4(ax, ay, bxo, byo), new Vector4(0, 0, 1, 1));
                    }
                    sg_end_pass();
                    BeginCanvas(layer.C, true);
                    for (int k = 0; k < _round.Count; k++)
                    {
                        var o = _round[k];
                        sg_apply_scissor_rect(o.X - ux, o.Y - uy, o.W, o.H, true);
                        DrawRuns(o.From, o.To, canvas: true, frame, toSmall);
                    }
                    sg_end_pass();
                    BeginCanvas(_canvasA, false);
                    // the small targets' texture coordinates from the canvas's (their first row is the box's top on a
                    // top-left back end, its bottom otherwise)
                    float ou = ux / (float)w, ov = sg_query_features().origin_top_left ? uy / (float)h : (h - uy - th) / (float)h;
                    var rect = new Vector4(ou, ov, w / (float)tw, h / (float)th);
                    for (int k = 0; k < _round.Count; k++)
                    {
                        var o = _round[k];
                        sg_apply_scissor_rect(o.X, o.Y, o.W, o.H, true);
                        Combine(layer.C, back.C, (int)o.Mode - (int)SlotBlend.Overlay, copy: false, final: false, new Vector4(1, 1, 0, 0), rect);
                    }
                    sg_apply_scissor_rect(0, 0, w, h, true);
                }
                ri = next;
            }
            Bloom(w, h, frame);
            sg_end_pass();
            _layered = true;
        }

        /// <summary>
        /// The glow of the batch's glowing slots (plan M12), as a bloom: each drawn at its strength into a target of half the
        /// canvas's size, then blurred as it is added onto the canvas over the whole batch, in the glowing slots' box only. One
        /// small pass and the canvas's pass opened again, however many slots glow.
        /// Called with the canvas's pass open; leaves it open.
        /// </summary>
        void Bloom(int w, int h, long frame)
        {
            sg_end_pass();
            bool made = MakeGlow(w, h, frame);
            BeginCanvas(_canvasA, false);
            if (!made) return;
            sg_apply_scissor_rect(_glowBox.x, _glowBox.y, _glowBox.w, _glowBox.h, true);
            Pass(_glowA, _glowPip, _linear, new Vector4(_glowGain, 2, _glowStep.X, _glowStep.Y), new Vector4(1, 1, 0, 0), new Vector4(0, 0, 1, 1));
            sg_apply_scissor_rect(0, 0, w, h, true);
        }

        /// <summary>
        /// The batch's glow into _glowA, outside any pass: every glowing slot drawn at its strength into a target of half the
        /// viewport's size (blurred when it is added, 13 taps out to half the largest reach). False: nothing glows in sight.
        /// </summary>
        bool MakeGlow(int w, int h, long frame)
        {
            var runs = _list.RunSpan;
            float radius = 0, most = 0;
            for (int r = 0; r < runs.Length; r++) if (runs[r].Glow > 0) { radius = MathF.Max(radius, runs[r].GlowRadius); most = MathF.Max(most, runs[r].Glow); }
            if (most <= 0) return false;
            // the glowing slots' pixels, grown by the reach: every glow pass and the sum stay in that box
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            for (int r = 0; r < runs.Length;)
            {
                if (runs[r].Glow <= 0) { r++; continue; }
                int key = runs[r].LayerKey, end = r;
                while (end < runs.Length && runs[end].LayerKey == key && runs[end].Glow > 0) end++;
                if (PixelBox(r, end, w, h, out int bx, out int by, out int bw, out int bh))
                { x0 = Math.Min(x0, bx); y0 = Math.Min(y0, by); x1 = Math.Max(x1, bx + bw); y1 = Math.Max(y1, by + bh); }
                r = end;
            }
            if (x1 <= x0) return false;                             // nothing glowing in sight
            int m = (int)MathF.Ceiling(radius * 2f) + 2;
            x0 = Math.Max(0, x0 - m); y0 = Math.Max(0, y0 - m); x1 = Math.Min(w, x1 + m); y1 = Math.Min(h, y1 + m);
            _glowBox = (x0, y0, x1 - x0, y1 - y0);
            int tw = (w + 1) / 2, th = (h + 1) / 2;
            if (_glowA.Image.id == 0 || _glowW != tw || _glowH != th)
            {
                FreeGlow();
                _glowA = MakeCanvas(tw, th, "a2d-glow");
                _glowW = tw; _glowH = th;
            }
            _glowGain = MathF.Max(1f, most);                        // a strength over 1 is added at the end (8 bits a channel)
            GlowPasses++;
            BeginCanvas(_glowA, true);
            for (int r = 0; r < runs.Length;)
            {
                if (runs[r].Glow <= 0) { r++; continue; }
                int key = runs[r].LayerKey, end = r;
                while (end < runs.Length && runs[end].LayerKey == key && runs[end].Glow > 0) end++;
                _drawScale = runs[r].Glow / _glowGain;
                DrawRuns(r, end, canvas: true, frame);
                r = end;
            }
            _drawScale = 1f;
            sg_end_pass();
            // the blur is done when the glow is added (one pass fewer for each blur on a tiled GPU)
            float step = MathF.Max(1f, radius) / 6.5f;            // the outer ring at half the reach, in half-size pixels
            _glowStep = new Vector2(step / tw, step / th);
            return true;
        }

        bool HasBlendLayers()
        {
            var runs = _list.RunSpan;
            for (int r = 0; r < runs.Length; r++) if (runs[r].Layer != SlotBlend.Normal) return true;
            return false;
        }

        bool _glowMade;
        (int x, int y, int w, int h) _glowBox;
        Vector2 _glowStep;
        float _glowGain = 1f;
        int _glowW, _glowH;

        void FreeGlow()
        {
            if (_glowA.Image.id != 0) { sg_destroy_view(_glowA.Color); sg_destroy_view(_glowA.Texture); sg_destroy_image(_glowA.Image); }
            _glowA = default;
        }

        float _drawScale = 1f;

        // The fragment shader's lights block (plan M12): ambient, counts, then 8 positions, colours and directions.
        readonly float[] _lightBlock = new float[(2 + 3 * DrawList.MaxLights) * 4];

        void FillLights()
        {
            var b = _lightBlock;
            var amb = _list.Ambient;
            b[0] = amb.R; b[1] = amb.G; b[2] = amb.B; b[3] = 0;
            var lights = _list.Lights;
            b[4] = lights.Length; b[5] = b[6] = b[7] = 0;
            for (int i = 0; i < lights.Length; i++)
            {
                ref readonly var l = ref lights[i];
                int p = 8 + i * 4, c = 8 + (DrawList.MaxLights + i) * 4, d = 8 + (2 * DrawList.MaxLights + i) * 4;
                // the shader works in radii of the light (small numbers: its floats may be half floats)
                b[p] = l.X; b[p + 1] = l.Y; b[p + 2] = l.Height / l.Radius; b[p + 3] = 1f / l.Radius;
                b[c] = l.Color.R * l.Intensity; b[c + 1] = l.Color.G * l.Intensity; b[c + 2] = l.Color.B * l.Intensity;
                b[c + 3] = Math.Clamp(l.Falloff - 1f, 0f, 1f);
                b[d] = l.DirX; b[d + 1] = l.DirY; b[d + 2] = l.Spot ? l.CosInner : -2; b[d + 3] = l.Spot ? l.CosOuter : -2;
            }
        }

        void ApplyLights(bool lit)
        {
            _lightBlock[3] = lit ? 1 : 0;
            fixed (float* p = _lightBlock)
                sg_apply_uniforms(UB_a2d_skel_lights, new sg_range { ptr = p, size = (nuint)(_lightBlock.Length * sizeof(float)) });
        }
        Canvas _glowA;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct SkelParams { public Matrix4x4 ViewProj; public Vector4 Scale; }

        /// <summary>Glows made by the last <see cref="Prepare"/>: 1 when slots glow (one small pass, blurred as it is added), else 0.</summary>
        public int GlowPasses { get; private set; }

        /// <summary>A full-target pass of the combine shader with a given pipeline, sampler and mode.</summary>
        void Pass(in Canvas source, sg_pipeline pipeline, sg_sampler sampler, Vector4 mode, Vector4 place, Vector4 rect)
        {
            sg_apply_pipeline(pipeline);
            var bind = new sg_bindings();
            bind.vertex_buffers[0] = _quad;
            bind.views[VIEW_a2d_comp_src] = source.Texture;
            bind.views[VIEW_a2d_comp_dst] = source.Texture;
            bind.samplers[SMP_a2d_comp_smp] = sampler;
            sg_apply_bindings(bind);
            var vs = stackalloc Vector4[3];
            vs[0] = new Vector4(sg_query_features().origin_top_left ? 1 : 0, 0, 0, 0); vs[1] = place; vs[2] = rect;
            sg_apply_uniforms(UB_a2d_comp_vs_params, new sg_range { ptr = vs, size = 48 });
            sg_apply_uniforms(UB_a2d_comp_fs_params, new sg_range { ptr = &mode, size = 16 });
            sg_draw(0, 6, 1);
            LastDrawCalls++;
        }

        struct LayerBox { public int From, To, X, Y, W, H; public SlotBlend Mode; }
        readonly List<LayerBox> _round = new(), _pending = new(), _held = new();

        static bool Overlaps(in LayerBox c, List<LayerBox> boxes)
        {
            for (int k = 0; k < boxes.Count; k++)
            {
                var o = boxes[k];
                if (c.X < o.X + o.W && o.X < c.X + c.W && c.Y < o.Y + o.H && o.Y < c.Y + c.H) return true;
            }
            return false;
        }

        // the small targets of a round (a backdrop copy and a layer), by size rounded up to 64 pixels; freed with the canvas
        struct Small2 { public Canvas C; public int W, H; }
        readonly Dictionary<(int, int), (Small2 back, Small2 layer)> _small = new();

        (Small2 back, Small2 layer) Small(int w, int h)
        {
            w = Math.Min((w + 63) / 64 * 64, _canvasW); h = Math.Min((h + 63) / 64 * 64, _canvasH);
            if (_small.TryGetValue((w, h), out var t)) return t;
            t = (new Small2 { C = MakeCanvas(w, h, "a2d-backdrop"), W = w, H = h }, new Small2 { C = MakeCanvas(w, h, "a2d-layer"), W = w, H = h });
            _small[(w, h)] = t;
            return t;
        }

        /// <summary>
        /// Layer rounds made by the last <see cref="Prepare"/>: three passes each; layered slots one after another share a
        /// round while their boxes do not overlap.
        /// </summary>
        public int LayerRounds { get; private set; }

        /// <summary>
        /// The pixels (top-left origin, a pixel of margin) runs [from, to) cover in a w x h canvas; false when none. A
        /// vertex behind the eye (a perspective view) gives the whole canvas.
        /// </summary>
        bool PixelBox(int from, int to, int w, int h, out int x, out int y, out int bw, out int bh)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            var runs = _list.RunSpan;
            var verts = _list.Vertices;
            var vp = _viewProj;
            bool all = false;
            for (int r = from; r < to && !all; r++)
            {
                ref readonly var run = ref runs[r];
                var vs = verts.Slice(run.VertexStart, run.VertexCount);
                for (int i = 0; i < vs.Length; i++)
                {
                    var c = Vector4.Transform(new Vector4(vs[i].X, vs[i].Y, 0, 1), vp);
                    if (c.W <= 1e-6f) { all = true; break; }
                    float nx = c.X / c.W, ny = c.Y / c.W;
                    if (nx < x0) x0 = nx; if (nx > x1) x1 = nx; if (ny < y0) y0 = ny; if (ny > y1) y1 = ny;
                }
            }
            if (all) { x = y = 0; bw = w; bh = h; return true; }
            // clip space to pixels, top row first
            int px0 = Math.Clamp((int)MathF.Floor((x0 * 0.5f + 0.5f) * w) - 1, 0, w), px1 = Math.Clamp((int)MathF.Ceiling((x1 * 0.5f + 0.5f) * w) + 1, 0, w);
            int py0 = Math.Clamp((int)MathF.Floor((0.5f - y1 * 0.5f) * h) - 1, 0, h), py1 = Math.Clamp((int)MathF.Ceiling((0.5f - y0 * 0.5f) * h) + 1, 0, h);
            x = px0; y = py0; bw = px1 - px0; bh = py1 - py0;
            return bw > 0 && bh > 0;
        }

        // ── the batch's vertices for this frame, uploaded once (by Prepare or End) ──
        bool _uploaded;
        int _voff, _ioff;

        bool UploadBatch()
        {
            if (_uploaded) return true;
            // The gradient ramps of vector shapes: uploaded again when a new gradient was made.
            if (PageTextures.RampVersion != GradientRamps.Version)
            {
                PageTextures.LoadRgba8(GradientRamps.Page, GradientRamps.Pixels, GradientRamps.Width, GradientRamps.Height, premultiplied: true);
                PageTextures.RampVersion = GradientRamps.Version;
            }
            // the glyph atlas of text: uploaded again when new letters were drawn into it
            if (PageTextures.GlyphVersion != GlyphAtlas.Version)
            {
                PageTextures.LoadRgba8(GlyphAtlas.Page, GlyphAtlas.Pixels, GlyphAtlas.Width, GlyphAtlas.Height, premultiplied: true);
                PageTextures.GlyphVersion = GlyphAtlas.Version;
            }
            int vbytes = _list.VertexCount * sizeof(DrawVertex), ibytes = _list.IndexCount * sizeof(ushort);
            if (vbytes > 0 && (sg_query_buffer_will_overflow(_vbuf, (nuint)vbytes) || sg_query_buffer_will_overflow(_ibuf, (nuint)ibytes)))
            {
                // Too much for this frame's buffers: grow them before the next batch and skip this one.
                while (_vcap * sizeof(DrawVertex) < vbytes * 2) _vcap *= 2;
                while (_icap * sizeof(ushort) < ibytes * 2) _icap *= 2;
                _grow = true;
                return false;
            }
            _voff = _ioff = 0;
            if (vbytes > 0)
            {
                fixed (DrawVertex* v = _list.Vertices) _voff = sg_append_buffer(_vbuf, new sg_range { ptr = v, size = (nuint)vbytes });
                fixed (ushort* ix = _list.Indices) _ioff = sg_append_buffer(_ibuf, new sg_range { ptr = ix, size = (nuint)ibytes });
            }
            _uploaded = true;
            return true;
        }

        /// <summary>
        /// Draws the particle effects of <see cref="ParticleEffectAttachment"/> slots in their places (plan M12); set by an
        /// effects runtime (src/Effekseer: <c>EffekseerAnim2D.Install()</c>). Without one they are left out.
        /// </summary>
        public static IParticleEffectDrawer? ParticleDrawer { get; set; }

        /// <summary>Issues the draw calls of runs [from, to) into the open pass (the game's, or a canvas).</summary>
        void DrawRuns(int from, int to, bool canvas, long frame, Matrix4x4? clip = null)
        {
            var vp = clip is { } c ? _viewProj * c : _viewProj;
            sg_pipeline current = default;
            bool viewOnly = false;      // the uniforms hold the plain view (not a block's transform with it)
            bool scissored = false;
            int litApplied = -1;        // the lights block as applied since the pipeline: -1 not yet, 0 unlit, 1 lit
            var runs = _list.RunSpan;
            FillLights();
            for (int ri = from; ri < to; ri++)
            {
                ref readonly var run = ref runs[ri];
                // a layout's clip: its rectangle as a scissor (a small target's clip already holds the round's boxes)
                if (clip == null && (run.Scissor || scissored))
                {
                    if (run.Scissor) { ApplyRunScissor(run, canvas); scissored = true; }
                    else { RestoreScissor(canvas); scissored = false; }
                }
                if (run.Effect != null)
                {
                    // a particle effect in this place (plan M12): drawn by the effects runtime, which sets its own state
                    if (ParticleDrawer != null)
                    {
                        var fmt = canvas ? new PassFormat { Color = sg_pixel_format.SG_PIXELFORMAT_RGBA8, Depth = sg_pixel_format.SG_PIXELFORMAT_NONE, Samples = 1 } : _format;
                        ParticleDrawer.Draw(run.Effect, vp, fmt);
                        LastDrawCalls++;
                        current = default; viewOnly = false;
                    }
                    continue;
                }
                var pip = Pipeline(run.Blend, DepthTest, canvas);
                if (pip.id != current.id) { sg_apply_pipeline(pip); current = pip; viewOnly = false; litApplied = -1; }
                int litWanted = run.Lit ? 1 : 0;
                if (litWanted != litApplied) { ApplyLights(litWanted == 1); litApplied = litWanted; }
                if (run.Block is { } block)
                {
                    // a static block: its GPU copy (made once), moved by the bone transform in front of the view
                    block.LastDrawn = frame;
                    if (block.GpuVertices == 0 && !Upload(block, frame)) continue;
                    var model = new Matrix4x4(run.A, run.C, 0, 0, run.B, run.D, 0, 0, 0, 0, 1, 0, run.X, run.Y, 0, 1);
                    var mvp = model * vp;
                    var bp = new SkelParams { ViewProj = mvp, Scale = new Vector4(_drawScale, 0, 0, 0) };
                    sg_apply_uniforms(UB_a2d_skel_params, new sg_range { ptr = &bp, size = (nuint)sizeof(SkelParams) });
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
                    var sp = new SkelParams { ViewProj = vp, Scale = new Vector4(_drawScale, 0, 0, 0) };
                    sg_apply_uniforms(UB_a2d_skel_params, new sg_range { ptr = &sp, size = (nuint)sizeof(SkelParams) });
                    viewOnly = true;
                }
                var bind = new sg_bindings();
                bind.vertex_buffers[0] = _vbuf;
                bind.vertex_buffer_offsets[0] = _voff + run.VertexStart * sizeof(DrawVertex);
                bind.index_buffer = _ibuf;
                bind.index_buffer_offset = _ioff;
                var page = run.Page;
                bind.views[VIEW_a2d_skel_tex] = page != null && page.RendererHandle != 0 ? new sg_view { id = page.RendererHandle } : _whiteView;
                bind.samplers[SMP_a2d_skel_smp] = page == null || page.Linear ? _linear : _nearest;
                sg_apply_bindings(bind);
                sg_draw((uint)run.IndexStart, (uint)run.IndexCount, 1);
                LastDrawCalls++;
            }
            if (scissored) RestoreScissor(canvas);
        }

        /// <summary>A run's world clip rectangle as a scissor in pixels (cut to the game's scissor; in a canvas, its own pixels).</summary>
        void ApplyRunScissor(in DrawRun run, bool canvas)
        {
            float vw = _vpW, vh = _vpH, ox = canvas ? 0 : ViewportX, oy = canvas ? 0 : ViewportY;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                var p = Vector4.Transform(new Vector4((k & 1) == 0 ? run.ScissorX0 : run.ScissorX1, (k & 2) == 0 ? run.ScissorY0 : run.ScissorY1, 0, 1), _viewProj);
                if (p.W <= 1e-6f) { RestoreScissor(canvas); return; }
                float px = ox + (p.X / p.W * 0.5f + 0.5f) * vw, py = oy + (0.5f - p.Y / p.W * 0.5f) * vh;
                x0 = MathF.Min(x0, px); x1 = MathF.Max(x1, px); y0 = MathF.Min(y0, py); y1 = MathF.Max(y1, py);
            }
            var (bx, by, bw, bh) = BaseScissor(canvas);
            int ix0 = Math.Max((int)MathF.Floor(x0), bx), iy0 = Math.Max((int)MathF.Floor(y0), by);
            int ix1 = Math.Min((int)MathF.Ceiling(x1), bx + bw), iy1 = Math.Min((int)MathF.Ceiling(y1), by + bh);
            sg_apply_scissor_rect(ix0, iy0, Math.Max(0, ix1 - ix0), Math.Max(0, iy1 - iy0), true);
        }

        (int x, int y, int w, int h) BaseScissor(bool canvas)
        {
            if (canvas || ScissorW <= 0) return (canvas ? 0 : ViewportX, canvas ? 0 : ViewportY, (int)MathF.Round(_vpW), (int)MathF.Round(_vpH));
            return (ScissorX, ScissorY, ScissorW, ScissorH);
        }

        void RestoreScissor(bool canvas)
        {
            var (x, y, w, h) = BaseScissor(canvas);
            sg_apply_scissor_rect(x, y, w, h, true);
        }

        // ── Layers: the canvas the batch is drawn into, the copy it swaps with, and one slot's layer ──
        struct Canvas
        {
            public sg_image Image;
            public sg_view Color, Texture;
            public sg_attachments Attachments;
        }

        Canvas _canvasA;
        int _canvasW, _canvasH;
        float _vpW, _vpH;
        bool _layered;
        sg_shader _compShader;
        sg_pipeline _compPip, _finalPip, _glowPip, _glowFinalPip;
        sg_buffer _quad;

        void EnsureCanvas(int w, int h)
        {
            if (_canvasA.Image.id != 0 && _canvasW == w && _canvasH == h) return;
            FreeCanvas();
            _canvasW = w; _canvasH = h;
            _canvasA = MakeCanvas(w, h, "a2d-canvas");
            EnsurePipelines();
        }

        /// <summary>The combine shader's quad and pipelines (made once).</summary>
        void EnsurePipelines()
        {
            if (_compShader.id != 0) return;
            _compShader = sg_make_shader(a2d_comp_shader_desc(sg_query_backend()));
            var quad = stackalloc float[] { -1, -1, 1, -1, 1, 1, -1, -1, 1, 1, -1, 1 };
            _quad = sg_make_buffer(new sg_buffer_desc { usage = { vertex_buffer = true, immutable = true }, data = new sg_range { ptr = quad, size = 12 * sizeof(float) }, label = "a2d-quad" });
            // the combine pass writes its result as it is; the final picture goes over the game's pass, premultiplied
            var comp = new sg_pipeline_desc { shader = _compShader, primitive_type = sg_primitive_type.SG_PRIMITIVETYPE_TRIANGLES, label = "a2d-combine" };
            comp.layout.attrs[ATTR_a2d_comp_cpos] = new sg_vertex_attr_state { format = sg_vertex_format.SG_VERTEXFORMAT_FLOAT2 };
            comp.depth.pixel_format = sg_pixel_format.SG_PIXELFORMAT_NONE;
            comp.colors[0].pixel_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8;
            comp.sample_count = 1;
            _compPip = sg_make_pipeline(comp);
            // a glow is added onto the canvas
            comp.colors[0].blend = new sg_blend_state
            {
                enabled = true,
                src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE, dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE,
                src_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ONE, dst_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ONE,
            };
            comp.label = "a2d-glow";
            _glowPip = sg_make_pipeline(comp);
            var fin = new sg_pipeline_desc { shader = _compShader, primitive_type = sg_primitive_type.SG_PRIMITIVETYPE_TRIANGLES, label = "a2d-canvas" };
            fin.layout.attrs[ATTR_a2d_comp_cpos] = new sg_vertex_attr_state { format = sg_vertex_format.SG_VERTEXFORMAT_FLOAT2 };
            fin.depth.pixel_format = _format.Depth;
            fin.depth.compare = sg_compare_func.SG_COMPAREFUNC_ALWAYS;
            fin.colors[0].pixel_format = _format.Color;
            fin.colors[0].blend = new sg_blend_state
            {
                enabled = true,
                src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE, dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                src_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ONE, dst_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
            };
            fin.sample_count = _format.Samples;
            _finalPip = sg_make_pipeline(fin);
            // a glow added over a batch drawn straight into the game's pass
            fin.colors[0].blend = new sg_blend_state
            {
                enabled = true,
                src_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE, dst_factor_rgb = sg_blend_factor.SG_BLENDFACTOR_ONE,
                src_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ZERO, dst_factor_alpha = sg_blend_factor.SG_BLENDFACTOR_ONE,
            };
            fin.label = "a2d-glow-final";
            _glowFinalPip = sg_make_pipeline(fin);
        }

        static Canvas MakeCanvas(int w, int h, string label)
        {
            var c = new Canvas
            {
                Image = sg_make_image(new sg_image_desc
                {
                    width = w, height = h, pixel_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8, sample_count = 1,
                    usage = { color_attachment = true }, label = label,
                }),
            };
            c.Color = sg_make_view(new sg_view_desc { color_attachment = { image = c.Image }, label = label });
            c.Texture = sg_make_view(new sg_view_desc { texture = { image = c.Image }, label = label });
            c.Attachments = default;
            c.Attachments.colors[0] = c.Color;
            return c;
        }

        void FreeCanvas()
        {
            if (_canvasA.Image.id != 0) { sg_destroy_view(_canvasA.Color); sg_destroy_view(_canvasA.Texture); sg_destroy_image(_canvasA.Image); }
            _canvasA = default;
            FreeGlow();
            foreach (var (b, l) in _small.Values)
            {
                sg_destroy_view(b.C.Color); sg_destroy_view(b.C.Texture); sg_destroy_image(b.C.Image);
                sg_destroy_view(l.C.Color); sg_destroy_view(l.C.Texture); sg_destroy_image(l.C.Image);
            }
            _small.Clear();
        }

        static void BeginCanvas(in Canvas c, bool clear, bool dontCare = false)
        {
            var action = default(sg_pass_action);
            action.colors[0].load_action = dontCare ? sg_load_action.SG_LOADACTION_DONTCARE : clear ? sg_load_action.SG_LOADACTION_CLEAR : sg_load_action.SG_LOADACTION_LOAD;
            action.colors[0].clear_value = new sg_color { r = 0, g = 0, b = 0, a = 0 };
            sg_begin_pass(new sg_pass { action = action, attachments = c.Attachments, label = "a2d-canvas" });
        }

        /// <summary>A full-viewport pass of the combine shader: source over backdrop by a mode, or (copy) the source alone.</summary>
        void Combine(in Canvas source, in Canvas backdrop, int mode, bool copy, bool final, Vector4 place, Vector4 rect)
        {
            sg_apply_pipeline(final ? _finalPip : _compPip);
            var b = new sg_bindings();
            b.vertex_buffers[0] = _quad;
            b.views[VIEW_a2d_comp_src] = source.Texture;
            b.views[VIEW_a2d_comp_dst] = backdrop.Texture;
            b.samplers[SMP_a2d_comp_smp] = _nearest;
            sg_apply_bindings(b);
            var vs = stackalloc Vector4[3];
            vs[0] = new Vector4(sg_query_features().origin_top_left ? 1 : 0, 0, 0, 0); vs[1] = place; vs[2] = rect;
            sg_apply_uniforms(UB_a2d_comp_vs_params, new sg_range { ptr = vs, size = 48 });
            var m = new Vector4(mode, copy ? 1 : 0, 0, 0);
            sg_apply_uniforms(UB_a2d_comp_fs_params, new sg_range { ptr = &m, size = 16 });
            sg_draw(0, 6, 1);
            LastDrawCalls++;
        }

        /// <summary>The canvas over the game's open pass (its viewport).</summary>
        void DrawCanvas() => Combine(_canvasA, _canvasA, 0, copy: true, final: true, new Vector4(1, 1, 0, 0), new Vector4(0, 0, 1, 1));

        /// <summary>
        /// Makes a block's GPU copy. Blocks keep their buffers until not drawn for a while; when they would fill a good part
        /// of Sokol's buffer pool (shapes replaced again and again, an editor's quick edits), those not drawn in the last
        /// two frames go first. False: no buffers to be had (the block is skipped this frame).
        /// </summary>
        static bool Upload(StaticBlock block, long frame)
        {
            int pool = sg_query_desc().buffer_pool_size;
            if (pool <= 0) pool = 128;
            if ((LiveBlocks.Count + 1) * 2 > pool * 3 / 4) FreeOlderThan(frame, 1);
            if (!MakeBuffers(block))
            {
                // the pool is full: blocks not drawn lately go, then once more
                FreeOlderThan(frame, 1);
                if (!MakeBuffers(block)) return false;
            }
            LiveBlocks.Add(block);
            return true;
        }

        static bool MakeBuffers(StaticBlock block)
        {
            sg_buffer vb, ib;
            fixed (DrawVertex* v = block.Vertices)
                vb = sg_make_buffer(new sg_buffer_desc
                {
                    usage = { vertex_buffer = true, immutable = true },
                    data = new sg_range { ptr = v, size = (nuint)(block.Vertices.Length * sizeof(DrawVertex)) },
                    label = "a2d-static-vertices",
                });
            fixed (ushort* ix = block.Indices)
                ib = sg_make_buffer(new sg_buffer_desc
                {
                    usage = { index_buffer = true, immutable = true },
                    data = new sg_range { ptr = ix, size = (nuint)(block.Indices.Length * sizeof(ushort)) },
                    label = "a2d-static-indices",
                });
            if (sg_query_buffer_state(vb) != sg_resource_state.SG_RESOURCESTATE_VALID || sg_query_buffer_state(ib) != sg_resource_state.SG_RESOURCESTATE_VALID)
            {
                sg_destroy_buffer(vb); sg_destroy_buffer(ib);
                return false;
            }
            block.GpuVertices = vb.id; block.GpuIndices = ib.id;
            return true;
        }

        /// <summary>Frees the GPU copies of blocks not drawn in the last <paramref name="frames"/> frames.</summary>
        static void FreeOlderThan(long frame, int frames)
        {
            Stale.Clear();
            for (int i = 0; i < LiveBlocks.Count; i++) if (frame - LiveBlocks[i].LastDrawn > frames) Stale.Add(LiveBlocks[i]);
            for (int i = 0; i < Stale.Count; i++) Free(Stale[i]);
        }

        /// <summary>GPU copies of blocks not drawn for a while are freed (made again if drawn again).</summary>
        static void FreeStale(long frame) => FreeOlderThan(frame, StaleFrames);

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
            FreeCanvas();
            if (_compShader.id != 0)
            {
                sg_destroy_pipeline(_compPip); sg_destroy_pipeline(_finalPip); sg_destroy_pipeline(_glowPip); sg_destroy_pipeline(_glowFinalPip); sg_destroy_buffer(_quad); sg_destroy_shader(_compShader);
                _compShader = default;
            }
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
        /// <summary>The version of <see cref="GlyphAtlas"/> on the GPU.</summary>
        internal static int GlyphVersion;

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
