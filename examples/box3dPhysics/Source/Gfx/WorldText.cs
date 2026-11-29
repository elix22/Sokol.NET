// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/world_text.h / world_text.c.
//
// World-space text: rasterized glyphs over a distance field halo.
//
// Owns the glyph atlas, one pipeline, and a per-frame glyph instance arena.
// Labels themselves are not submitted here: text.c already collects them via
// DrawString, and this module drains the world-space ones at submit time and
// turns each character into a quad. Screen-space labels stay with the GUI
// shell, which is the right tool for something genuinely 2D.
//
// A label anchors at a world point but holds a fixed pixel height and ignores
// scene depth. What this buys over UI-drawn labels is the halo and one draw
// call for the whole frame.
//
// The atlas bakes at init from the embedded TTF, two channels: coverage for the
// glyph body, a distance field for the halo. It bakes at the size labels draw
// at, and the quads land on whole pixels, so the body samples one texel to one
// pixel and reads as crisply as a UI font. Scale independence is no loss here:
// labels are one fixed size, and a size change just rebakes.
//
// PORT NOTE: the native bake calls stb_truetype directly (stbtt_GetCodepointBitmap
// for R, stbtt_GetCodepointSDF for G). Sokol.NET has no stb_truetype binding, so:
//  * R (coverage) comes from fontstash (bound in Sokol.NET, built on the same
//    stb_truetype): it rasterizes with stbtt_MakeGlyphBitmap at
//    stbtt_ScaleForPixelHeight(size), the same call and scale as
//    stbtt_GetCodepointBitmap, so the body bitmap is the same.
//  * G (distance) is derived from that coverage bitmap on the CPU (see
//    BuildDistanceField) instead of from the outline curves. It only drives the
//    2 px halo fade, so the visual difference is a slightly less exact falloff.
//  * Font metrics (hhea ascent/descent, hmtx advances, cmap) are read from the
//    TTF tables here (TtfMetrics) the way stb_truetype reads them, because
//    fontstash only exposes whole-pixel advances.
//
// Pass placement matches overlay.c exactly: the renderer calls WorldTextSubmit
// in the post-tone map pass, after tone map and the highlight outline.

using System.Runtime.CompilerServices;
using static Sokol.Fontstash;
using static Sokol.SG.sg_blend_factor;
using static Sokol.SG.sg_blend_op;
using static Sokol.SG.sg_compare_func;
using static Sokol.SG.sg_cull_mode;
using static Sokol.SG.sg_filter;
using static Sokol.SG.sg_index_type;
using static Sokol.SG.sg_wrap;
using WorldTextSh = world_text_shader_cs_world_text.Shaders;
#if WEB || __ANDROID__
using static Box3DSamples.WebInstancing;
using WorldTextWebSh = world_text_web_shader_cs_world_text.Shaders;
#endif

namespace Box3DSamples;

public static unsafe partial class WorldText
{
    // Printable ASCII. Labels are numbers, ids and short type names, so this
    // range covers everything the samples emit. Anything outside draws as '?'.
    private const int FIRST_CHAR = 32;
    private const int CHAR_COUNT = 95;

    // Distance range carried around each outline, in pixels. The halo fades inside
    // it, so this bounds how far the fade can reach.
    private const int SDF_PADDING = 4;
    private const int SDF_ONEDGE = 128;

    // One transparent column and row between packed glyphs so a bilinear tap at
    // a glyph edge cannot reach its neighbour.
    private const int GLYPH_GAP = 1;

    private const int ATLAS_DIM = 512;

    // 1024 labels of 32 characters, matching text.c's label cap. Overflow drops
    // glyphs rather than growing.
    private const int MAX_GLYPHS = 32768;

    // The swap chain (color + depth) and the color-only offscreen test target.
    // Mirrors overlay.c's cache.
    private const int TEXT_MAX_PIPELINES = 2;

    // Pen-relative glyph box and atlas window. The box is in pixels and whole, so a
    // quad placed at a whole pixel covers its atlas cell one texel to one pixel. The
    // advance stays fractional: rounding every advance instead of every origin would
    // drift the whole word.
    private struct Glyph
    {
        public float x0, y0, x1, y1; // origin at the top left of the line box, Y down
        public float u0, v0, u1, v1;
        public float advance;
    }

    private struct PipelineSlot
    {
        public sg_pixel_format colorFormat;
        public sg_pixel_format depthFormat;
        public sg_pipeline pipeline;
    }

    private struct WorldTextState
    {
        // Built from scratch inside each submit rather than accumulated across the
        // frame, so a flat array beats the arena the overlay needs.
        public WorldTextSh.world_text_glyph_instance_t* instances;
        public int glyphCount;

        public sg_shader shader;
        public sg_image atlas;
        public sg_view atlasView;
        public sg_sampler atlasSampler;

        public sg_buffer instBuf;
        public sg_view instView;

        public int pipelineCount;

        public float pixelHeight;
        public float haloPixels;

        public bool ready;
    }

    private static WorldTextState s_text;
    private static readonly Glyph[] s_glyphs = new Glyph[CHAR_COUNT];
    private static readonly PipelineSlot[] s_textPipelines = new PipelineSlot[TEXT_MAX_PIPELINES];

    // Rasterize printable ASCII into one RG8 atlas and fill the glyph table. R is a
    // coverage bitmap, G a distance field, both from the same glyph at the same
    // scale so they agree on where the edge is.
    //
    // The bake tracks the size labels draw at, which is what buys the glyph body its
    // crispness: a coverage bitmap sampled one texel to one pixel is exactly what a
    // UI font renderer puts on screen, and no distance field reproduces that at 14
    // pixels because it cannot grid fit. The halo has no such constraint, so it
    // keeps the field, which is smooth at any size and gives a fade for free.
    //
    // Packing is a shelf: glyphs from a single bake size have near-uniform heights,
    // so rows waste little and this stands in for a real rect packer.
    private static bool BakeAtlas()
    {
        byte* fontData = GetFontBytes(out int fontSize);

        TtfMetrics metrics;
        if (!TtfMetrics.Init(fontData, fontSize, out metrics))
        {
            SLog.Error(CFormat.Format("[world_text] font init failed on %d embedded bytes of %s", fontSize, GetFontName()), "box3d");
            return false;
        }

        GlyphRasterizer raster;
        if (!GlyphRasterizer.Init(fontData, fontSize, s_text.pixelHeight, out raster))
        {
            SLog.Error(CFormat.Format("[world_text] fontstash init failed on %d embedded bytes of %s", fontSize, GetFontName()), "box3d");
            return false;
        }

        // ScaleForPixelHeight makes ascent-to-descent exactly the label height.
        float scale = metrics.ScaleForPixelHeight(s_text.pixelHeight);
        int ascent = metrics.ascent;

        // Whole pixels, so a glyph box stays whole and lands on the pixel grid. A
        // fractional baseline would put every horizontal stroke between two rows.
        float ascentPixels = MathF.Floor((float)ascent * scale + 0.5f);

        byte* atlas = (byte*)NativeMemory.AllocZeroed((nuint)ATLAS_DIM * ATLAS_DIM * 2);
        if (atlas == null)
        {
            raster.Shutdown();
            return false;
        }

        float invDim = 1.0f / (float)ATLAS_DIM;
        float distanceScale = (float)SDF_ONEDGE / (float)SDF_PADDING;

        int penX = 0;
        int penY = 0;
        int shelfHeight = 0;
        bool ok = true;

        for (int i = 0; i < CHAR_COUNT; ++i)
        {
            int codepoint = FIRST_CHAR + i;
            ref Glyph glyph = ref s_glyphs[i];
            glyph = default;

            metrics.GetCodepointHMetrics(codepoint, out int advance, out _);
            glyph.advance = (float)advance * scale;

            // C: stbtt_GetCodepointSDF. Returns null for an empty glyph box.
            if (!raster.RasterizeCodepoint(codepoint, out byte* bitmap, out int bitmapStride, out int bw, out int bh, out int bxoff,
                    out int byoff))
            {
                // Space and friends carry an advance but no outline.
                continue;
            }
            int w = bw + 2 * SDF_PADDING;
            int h = bh + 2 * SDF_PADDING;
            int xoff = bxoff - SDF_PADDING;
            int yoff = byoff - SDF_PADDING;

            if (penX + w > ATLAS_DIM)
            {
                penX = 0;
                penY += shelfHeight;
                shelfHeight = 0;
            }
            if (penY + h > ATLAS_DIM)
            {
                SLog.Error(CFormat.Format("[world_text] atlas full at codepoint %d, raise ATLAS_DIM or lower the label size", codepoint),
                    "box3d");
                ok = false;
                break;
            }

            BuildDistanceField(bitmap, bitmapStride, bw, bh, atlas, penX, penY, distanceScale);

            // The coverage bitmap shares the cell. stb derives both boxes from the
            // same glyph box and only the field pads it, so the offsets differ by
            // exactly the padding, but take it from the reported corners anyway.
            {
                int insetX = bxoff - xoff;
                int insetY = byoff - yoff;
                for (int row = 0; row < bh; ++row)
                {
                    int y = insetY + row;
                    if (y < 0 || y >= h)
                    {
                        continue;
                    }
                    byte* dst = atlas + ((nuint)(penY + y) * ATLAS_DIM + (nuint)penX) * 2;
                    byte* src = bitmap + (nuint)row * (nuint)bitmapStride;
                    for (int col = 0; col < bw; ++col)
                    {
                        int x = insetX + col;
                        if (x >= 0 && x < w)
                        {
                            dst[x * 2] = src[col];
                        }
                    }
                }
            }

            // stb reports the box against the baseline with Y down. Shift it to
            // the top of the line box so an anchor lands where ImGui put it, and
            // existing call sites that pad with leading spaces still read right.
            glyph.x0 = (float)xoff;
            glyph.y0 = (float)yoff + ascentPixels;
            glyph.x1 = (float)(xoff + w);
            glyph.y1 = (float)yoff + ascentPixels + (float)h;

            glyph.u0 = (float)penX * invDim;
            glyph.v0 = (float)penY * invDim;
            glyph.u1 = (float)(penX + w) * invDim;
            glyph.v1 = (float)(penY + h) * invDim;

            penX += w + GLYPH_GAP;
            if (h + GLYPH_GAP > shelfHeight)
            {
                shelfHeight = h + GLYPH_GAP;
            }
        }

        raster.Shutdown();

        if (ok)
        {
            // A resize rebakes, so drop whatever the last size produced.
            if (s_text.atlasView.id != 0)
            {
                sg_destroy_view(s_text.atlasView);
                s_text.atlasView.id = 0;
            }
            if (s_text.atlas.id != 0)
            {
                sg_destroy_image(s_text.atlas);
                s_text.atlas.id = 0;
            }

            sg_image_desc imgDesc = default;
            imgDesc.width = ATLAS_DIM;
            imgDesc.height = ATLAS_DIM;
            imgDesc.num_mipmaps = 1;
            imgDesc.pixel_format = SG_PIXELFORMAT_RG8;
            imgDesc.data.mip_levels[0].ptr = atlas;
            imgDesc.data.mip_levels[0].size = (nuint)ATLAS_DIM * ATLAS_DIM * 2;
            imgDesc.label = "world_text_atlas";
            s_text.atlas = sg_make_image(imgDesc);

            sg_view_desc viewDesc = default;
            viewDesc.texture.image = s_text.atlas;
            viewDesc.label = "world_text_atlas_view";
            s_text.atlasView = sg_make_view(viewDesc);

            if (s_text.atlasSampler.id == 0)
            {
                // Nearest would do for the body, which is sampled one texel to one
                // pixel, but the field wants filtering at the cell edges.
                sg_sampler_desc sampDesc = default;
                sampDesc.min_filter = SG_FILTER_LINEAR;
                sampDesc.mag_filter = SG_FILTER_LINEAR;
                sampDesc.wrap_u = SG_WRAP_CLAMP_TO_EDGE;
                sampDesc.wrap_v = SG_WRAP_CLAMP_TO_EDGE;
                sampDesc.label = "world_text_atlas_sampler";
                s_text.atlasSampler = sg_make_sampler(sampDesc);
            }
        }

        NativeMemory.Free(atlas);
        return ok;
    }

    // PORT: replaces stbtt_GetCodepointSDF. Writes the G channel of one atlas cell
    // (bw + 2 * SDF_PADDING by bh + 2 * SDF_PADDING) from the glyph's coverage
    // bitmap, with stb's encoding: onedge + distanceScale * signed distance in
    // pixels, positive inside, clamped to 0..255 and truncated.
    //
    // The edge is taken from the coverage: a pixel with coverage c sits about
    // (0.5 - c) pixels outside the outline, so a partially covered pixel, or a
    // solid pixel next to one of the other side, is an edge sample. A pixel's
    // distance is the shortest (offset to the sample + the sample's own distance
    // to the edge), over samples close enough to matter (the value saturates
    // SDF_PADDING pixels out). Exact for straight hard edges, a close bound
    // elsewhere, which is all a 2 px fading halo needs.
    private static void BuildDistanceField(byte* bitmap, int stride, int bw, int bh, byte* atlas, int penX, int penY,
        float distanceScale)
    {
        int w = bw + 2 * SDF_PADDING;
        int h = bh + 2 * SDF_PADDING;
        const int searchRadius = SDF_PADDING + 1;

        for (int cy = 0; cy < h; ++cy)
        {
            byte* dst = atlas + ((nuint)(penY + cy) * ATLAS_DIM + (nuint)penX) * 2;
            for (int cx = 0; cx < w; ++cx)
            {
                int px = cx - SDF_PADDING;
                int py = cy - SDF_PADDING;
                bool inside = Coverage(bitmap, stride, bw, bh, px, py) >= 128;

                float minDist = (float)(SDF_PADDING + 2);
                for (int qy = py - searchRadius; qy <= py + searchRadius; ++qy)
                {
                    for (int qx = px - searchRadius; qx <= px + searchRadius; ++qx)
                    {
                        float edge = EdgeOffset(bitmap, stride, bw, bh, qx, qy);
                        if (edge < 0.0f)
                        {
                            continue;
                        }
                        float dx = (float)(qx - px);
                        float dy = (float)(qy - py);
                        float dist = MathF.Sqrt(dx * dx + dy * dy) + edge;
                        if (dist < minDist)
                        {
                            minDist = dist;
                        }
                    }
                }

                if (!inside)
                {
                    minDist = -minDist; // if outside the shape, value is negative
                }
                float val = (float)SDF_ONEDGE + distanceScale * minDist;
                if (val < 0.0f)
                    val = 0.0f;
                else if (val > 255.0f)
                    val = 255.0f;
                dst[cx * 2 + 1] = (byte)val;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Coverage(byte* bitmap, int stride, int bw, int bh, int x, int y)
    {
        if (x < 0 || y < 0 || x >= bw || y >= bh)
        {
            return 0;
        }
        return bitmap[(nuint)y * (nuint)stride + (nuint)x];
    }

    // Distance (pixels) from the center of pixel (x, y) to the outline when the
    // pixel is an edge sample, else -1.
    private static float EdgeOffset(byte* bitmap, int stride, int bw, int bh, int x, int y)
    {
        int c = Coverage(bitmap, stride, bw, bh, x, y);
        if (c > 0 && c < 255)
        {
            return MathF.Abs(0.5f - (float)c / 255.0f);
        }
        bool inside = c >= 128;
        if ((Coverage(bitmap, stride, bw, bh, x - 1, y) >= 128) != inside ||
            (Coverage(bitmap, stride, bw, bh, x + 1, y) >= 128) != inside ||
            (Coverage(bitmap, stride, bw, bh, x, y - 1) >= 128) != inside ||
            (Coverage(bitmap, stride, bw, bh, x, y + 1) >= 128) != inside)
        {
            return 0.5f;
        }
        return -1.0f;
    }

    // Lazily create (and cache) the pipeline for one output format pair, same
    // scheme and same blend state as overlay.c. Depth compare is ALWAYS with
    // writes off: a label is meant to be read, so it draws over whatever the
    // scene put in front of it.
    private static bool EnsurePipeline(sg_pixel_format colorFormat, sg_pixel_format depthFormat, out sg_pipeline outPipeline)
    {
        for (int i = 0; i < s_text.pipelineCount; ++i)
        {
            if (s_textPipelines[i].colorFormat == colorFormat && s_textPipelines[i].depthFormat == depthFormat)
            {
                outPipeline = s_textPipelines[i].pipeline;
                return true;
            }
        }
        if (s_text.pipelineCount >= TEXT_MAX_PIPELINES)
        {
            SLog.Error(CFormat.Format("[world_text] pipeline cache exhausted (max %d format pairs)", TEXT_MAX_PIPELINES), "box3d");
            outPipeline = default;
            return false;
        }

        sg_pipeline_desc pdesc = default;
        pdesc.shader = s_text.shader;
        // No VBO / no IBO, the VS expands six vertices per instance.
        pdesc.index_type = SG_INDEXTYPE_NONE;
#if WEB || __ANDROID__
        AddInstanceAttrs(ref pdesc, 0, sizeof(WorldTextSh.world_text_glyph_instance_t), WorldTextWebSh.ATTR_world_text_prog_inst_anchor, 4);
#endif
        pdesc.cull_mode = SG_CULLMODE_NONE;
        pdesc.colors[0].pixel_format = colorFormat;
        pdesc.color_count = 1;
        // Premultiplied-alpha blend. The FS emits premultiplied color, which is
        // also what makes the halo work: alpha without color resolves to black.
        pdesc.colors[0].blend.enabled = true;
        pdesc.colors[0].blend.src_factor_rgb = SG_BLENDFACTOR_ONE;
        pdesc.colors[0].blend.dst_factor_rgb = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        pdesc.colors[0].blend.op_rgb = SG_BLENDOP_ADD;
        pdesc.colors[0].blend.src_factor_alpha = SG_BLENDFACTOR_ONE;
        pdesc.colors[0].blend.dst_factor_alpha = SG_BLENDFACTOR_ONE_MINUS_SRC_ALPHA;
        pdesc.colors[0].blend.op_alpha = SG_BLENDOP_ADD;
        pdesc.depth.pixel_format = depthFormat;
        pdesc.depth.compare = SG_COMPAREFUNC_ALWAYS;
        pdesc.depth.write_enabled = false;
        pdesc.sample_count = 1;
        pdesc.label = "world_text_pipeline";
        sg_pipeline pipeline = sg_make_pipeline(pdesc);

        s_textPipelines[s_text.pipelineCount].colorFormat = colorFormat;
        s_textPipelines[s_text.pipelineCount].depthFormat = depthFormat;
        s_textPipelines[s_text.pipelineCount].pipeline = pipeline;
        ++s_text.pipelineCount;

        outPipeline = pipeline;
        return true;
    }

    // Bakes the glyph atlas from the embedded font, so labels do not depend on the
    // working directory. Logs and stays inert if the bake fails rather than taking
    // the whole app with it.
    public static void WorldTextInit()
    {
        if (s_text.ready)
        {
            return;
        }

        s_text.pixelHeight = MathF.Floor(13.0f * sapp_dpi_scale());
        s_text.haloPixels = 2.0f;

        if (BakeAtlas() == false)
        {
            return;
        }

        s_text.instances = (WorldTextSh.world_text_glyph_instance_t*)NativeMemory.Alloc(
            (nuint)MAX_GLYPHS * (nuint)sizeof(WorldTextSh.world_text_glyph_instance_t));
        if (s_text.instances == null)
        {
            SLog.Error("[world_text] failed to allocate glyph instances", "box3d");

            // Clean up
            sg_destroy_sampler(s_text.atlasSampler);
            s_text.atlasSampler.id = 0;
            sg_destroy_view(s_text.atlasView);
            s_text.atlasView.id = 0;
            sg_destroy_image(s_text.atlas);
            s_text.atlas.id = 0;

            return;
        }

#if WEB || __ANDROID__
        s_text.instBuf = MakeInstanceBuffer((nuint)MAX_GLYPHS * (nuint)sizeof(WorldTextSh.world_text_glyph_instance_t), "world_text_glyph_instances");
#else
        sg_buffer_desc bufDesc = default;
        bufDesc.usage.storage_buffer = true;
        bufDesc.usage.stream_update = true;
        bufDesc.size = (nuint)MAX_GLYPHS * (nuint)sizeof(WorldTextSh.world_text_glyph_instance_t);
        bufDesc.label = "world_text_glyph_instances";
        s_text.instBuf = sg_make_buffer(bufDesc);

        sg_view_desc instViewDesc = default;
        instViewDesc.storage_buffer.buffer = s_text.instBuf;
        instViewDesc.label = "world_text_glyph_instances_view";
        s_text.instView = sg_make_view(instViewDesc);
#endif

#if WEB || __ANDROID__
        s_text.shader = sg_make_shader(WorldTextWebSh.world_text_prog_shader_desc(sg_query_backend()));
#else
        s_text.shader = sg_make_shader(WorldTextSh.world_text_prog_shader_desc(sg_query_backend()));
#endif

        s_text.ready = true;
    }

    public static void WorldTextShutdown()
    {
        if (!s_text.ready)
        {
            return;
        }
        for (int i = 0; i < s_text.pipelineCount; ++i)
        {
            sg_destroy_pipeline(s_textPipelines[i].pipeline);
            s_textPipelines[i].pipeline.id = 0;
            s_textPipelines[i].colorFormat = SG_PIXELFORMAT_NONE;
            s_textPipelines[i].depthFormat = SG_PIXELFORMAT_NONE;
        }
        s_text.pipelineCount = 0;
        sg_destroy_shader(s_text.shader);
        s_text.shader.id = 0;
        sg_destroy_view(s_text.instView);
        s_text.instView.id = 0;
        sg_destroy_buffer(s_text.instBuf);
        s_text.instBuf.id = 0;
        sg_destroy_sampler(s_text.atlasSampler);
        s_text.atlasSampler.id = 0;
        sg_destroy_view(s_text.atlasView);
        s_text.atlasView.id = 0;
        sg_destroy_image(s_text.atlas);
        s_text.atlas.id = 0;
        NativeMemory.Free(s_text.instances);
        s_text.instances = null;
        s_text.glyphCount = 0;
        s_text.ready = false;
    }

    // Walk this frame's labels and lay each one out into glyph quads. Advances
    // accumulate along the pen, so a label's characters share an anchor and differ
    // only in their pen offset, which keeps the whole string bill-boarding as one.
    // The pen accumulates fractionally and each origin rounds off it, so spacing
    // stays true across a word while every glyph still starts on a whole pixel.
    private static void BuildGlyphs()
    {
        s_text.glyphCount = 0;

        int count = GetTextCount();

        for (int i = 0; i < count; ++i)
        {
            TextEntry* entry = GetTextAt(i);
            if (entry->space != TEXT_SPACE_WORLD)
            {
                continue;
            }

            Vec4 color = entry->color;
            float pen = 0.0f;

            for (byte* p = entry->text; *p != 0; ++p)
            {
                int index = (int)*p - FIRST_CHAR;
                if (index < 0 || index >= CHAR_COUNT)
                {
                    index = '?' - FIRST_CHAR;
                }
                ref Glyph glyph = ref s_glyphs[index];

                // Space has an advance but no box, and nothing else should reach
                // the rasterizer with zero area either.
                if (glyph.x1 > glyph.x0 && glyph.y1 > glyph.y0)
                {
                    if (s_text.glyphCount >= MAX_GLYPHS)
                    {
                        return;
                    }
                    float originX = MathF.Floor(pen + 0.5f);

                    WorldTextSh.world_text_glyph_instance_t* inst = &s_text.instances[s_text.glyphCount];
                    inst->anchor = MakeVec4(entry->worldPos.x, entry->worldPos.y, entry->worldPos.z, 0.0f);
                    inst->rect = MakeVec4(originX + glyph.x0, glyph.y0, glyph.x1 - glyph.x0, glyph.y1 - glyph.y0);
                    inst->uv = MakeVec4(glyph.u0, glyph.v0, glyph.u1, glyph.v1);
                    inst->color = color;
                    s_text.glyphCount++;
                }

                pen += glyph.advance;
            }
        }
    }

    // Encode world label draws into the currently-open render pass. Called once
    // per frame from the post-tone map pass, after tone map + highlight outline.
    // No-op when no world labels were submitted this frame.
    //
    // Arguments match OverlaySubmit minus the depth pre-pass views, which labels
    // have no use for, see Overlay.cs for what each one carries.
    public static void WorldTextSubmit(int width, int height, in Mat4 view, in Mat4 viewInv, in Mat4 proj, in Mat4 projInv,
        b3Vec3 cameraPos, float time, sg_pixel_format colorFormat, sg_pixel_format depthFormat)
    {
        if (!s_text.ready)
        {
            return;
        }

        BuildGlyphs();
        if (s_text.glyphCount == 0)
        {
            return;
        }

        if (!EnsurePipeline(colorFormat, depthFormat, out sg_pipeline pipeline))
        {
            return;
        }

        Mat4 view_proj = MulMM4(proj, view);
        // inv(P*V) = inv(V)*inv(P), see overlay.c for why both inverses arrive
        // prebuilt rather than being inverted here.
        Mat4 inv_view_proj = MulMM4(viewInv, projInv);
        float w = (float)width;
        float h = (float)height;

        WorldTextSh.world_text_ub_frame_t ub = default;
        ub.view = view;
        ub.proj = proj;
        ub.view_proj = view_proj;
        ub.inv_view_proj = inv_view_proj;
        ub.camera_pos = MakeVec4(cameraPos.x, cameraPos.y, cameraPos.z, time);
        ub.viewport = MakeVec4(w, h, w > 0.0f ? 1.0f / w : 0.0f, h > 0.0f ? 1.0f / h : 0.0f);

        // Halo width in pixels plus the distance one pixel spans, which the bake fixes
        // since the field is rasterized at the size it draws at. The field saturates
        // SDF_PADDING pixels out, so that is the ceiling on the fade.
        WorldTextSh.world_text_ub_text_style_t styleUb = default;
        float distancePerPixel = ((float)SDF_ONEDGE / (float)SDF_PADDING) / 255.0f;
        styleUb.style_params = MakeVec4(s_text.haloPixels, (float)SDF_ONEDGE / 255.0f, distancePerPixel, 0.0f);

        // .w is strength at the glyph edge
        styleUb.halo_params = MakeVec4(0.2f, 0.2f, 0.2f, 0.2f);

        sg_range instanceRange;
        instanceRange.ptr = s_text.instances;
        instanceRange.size = (nuint)s_text.glyphCount * (nuint)sizeof(WorldTextSh.world_text_glyph_instance_t);
        sg_update_buffer(s_text.instBuf, instanceRange);

        sg_apply_pipeline(pipeline);
        sg_bindings bindings = default;
#if WEB || __ANDROID__
        bindings.vertex_buffers[0] = s_text.instBuf;
#else
        bindings.views[WorldTextSh.VIEW_world_text_glyph_instances] = s_text.instView;
#endif
        bindings.views[WorldTextSh.VIEW_world_text_tex_sdf] = s_text.atlasView;
        bindings.samplers[WorldTextSh.SMP_world_text_smp_sdf] = s_text.atlasSampler;
        sg_apply_bindings(bindings);
        sg_apply_uniforms(WorldTextSh.UB_world_text_ub_frame,
            new sg_range { ptr = &ub, size = (nuint)sizeof(WorldTextSh.world_text_ub_frame_t) });
        sg_apply_uniforms(WorldTextSh.UB_world_text_ub_text_style,
            new sg_range { ptr = &styleUb, size = (nuint)sizeof(WorldTextSh.world_text_ub_text_style_t) });
        sg_draw(0, 6, (uint)s_text.glyphCount);
    }

    // ------------------------------------------------------------------------
    // PORT: the stb_truetype pieces world_text.c calls, rebuilt on what Sokol.NET binds.

    // The font tables stb_truetype reads for metrics: hhea (ascent / descent /
    // numberOfHMetrics), hmtx (advances) and cmap (codepoint -> glyph index),
    // with stb's subtable choice and lookups (formats 0, 4, 6, 12, 13).
    private struct TtfMetrics
    {
        private byte* data;
        private int size;
        private int hhea;
        private int hmtx;
        private int indexMap;
        public int ascent;
        public int descent;
        private int numberOfHMetrics;

        private readonly ushort U16(int offset) => offset + 2 <= size ? (ushort)((data[offset] << 8) | data[offset + 1]) : (ushort)0;
        private readonly short S16(int offset) => (short)U16(offset);
        private readonly uint U32(int offset) =>
            offset + 4 <= size ? ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3] : 0u;

        private readonly int FindTable(string tag)
        {
            int numTables = U16(4);
            for (int i = 0; i < numTables; ++i)
            {
                int loc = 12 + 16 * i;
                if (loc + 16 > size)
                    break;
                if (data[loc] == tag[0] && data[loc + 1] == tag[1] && data[loc + 2] == tag[2] && data[loc + 3] == tag[3])
                    return (int)U32(loc + 8);
            }
            return 0;
        }

        // C: stbtt_InitFont (the parts metrics need). Font offset 0, a plain TTF.
        public static bool Init(byte* fontData, int fontSize, out TtfMetrics m)
        {
            m = default;
            m.data = fontData;
            m.size = fontSize;
            if (fontData == null || fontSize < 12)
                return false;

            int cmap = m.FindTable("cmap");
            m.hhea = m.FindTable("hhea");
            m.hmtx = m.FindTable("hmtx");
            if (cmap == 0 || m.hhea == 0 || m.hmtx == 0)
                return false;

            // stb: the last Microsoft Unicode (BMP or full) or Unicode-platform record wins.
            int numTables = m.U16(cmap + 2);
            m.indexMap = 0;
            for (int i = 0; i < numTables; ++i)
            {
                int record = cmap + 4 + 8 * i;
                int platform = m.U16(record);
                if (platform == 3) // STBTT_PLATFORM_ID_MICROSOFT
                {
                    int encoding = m.U16(record + 2);
                    if (encoding == 1 || encoding == 10) // STBTT_MS_EID_UNICODE_BMP / _FULL
                        m.indexMap = cmap + (int)m.U32(record + 4);
                }
                else if (platform == 0) // STBTT_PLATFORM_ID_UNICODE
                {
                    m.indexMap = cmap + (int)m.U32(record + 4);
                }
            }
            if (m.indexMap == 0)
                return false;

            m.ascent = m.S16(m.hhea + 4);
            m.descent = m.S16(m.hhea + 6);
            m.numberOfHMetrics = m.U16(m.hhea + 34);
            return m.ascent - m.descent != 0 && m.numberOfHMetrics > 0;
        }

        // C: stbtt_ScaleForPixelHeight
        public readonly float ScaleForPixelHeight(float height)
        {
            int fheight = ascent - descent;
            return height / (float)fheight;
        }

        // C: stbtt_FindGlyphIndex
        public readonly int FindGlyphIndex(int unicode)
        {
            int format = U16(indexMap);
            if (format == 0)
            {
                int bytes = U16(indexMap + 2);
                if (unicode < bytes - 6)
                    return data[indexMap + 6 + unicode];
                return 0;
            }
            if (format == 6)
            {
                int first = U16(indexMap + 6);
                int count = U16(indexMap + 8);
                if (unicode >= first && unicode < first + count)
                    return U16(indexMap + 10 + (unicode - first) * 2);
                return 0;
            }
            if (format == 4)
            {
                if (unicode > 0xffff)
                    return 0;
                int segcount = U16(indexMap + 6) >> 1;
                for (int item = 0; item < segcount; ++item)
                {
                    int end = U16(indexMap + 14 + item * 2);
                    if (unicode > end)
                        continue;
                    int start = U16(indexMap + 14 + segcount * 2 + 2 + 2 * item);
                    if (unicode < start)
                        return 0;
                    int offset = U16(indexMap + 14 + segcount * 6 + 2 + 2 * item);
                    if (offset == 0)
                        return (ushort)(unicode + S16(indexMap + 14 + segcount * 4 + 2 + 2 * item));
                    return U16(offset + (unicode - start) * 2 + indexMap + 14 + segcount * 6 + 2 + 2 * item);
                }
                return 0;
            }
            if (format == 12 || format == 13)
            {
                uint ngroups = U32(indexMap + 12);
                for (int g = 0; g < (int)ngroups; ++g)
                {
                    int group = indexMap + 16 + g * 12;
                    uint startChar = U32(group);
                    uint endChar = U32(group + 4);
                    if ((uint)unicode < startChar)
                        return 0;
                    if ((uint)unicode <= endChar)
                    {
                        uint startGlyph = U32(group + 8);
                        return format == 12 ? (int)(startGlyph + (uint)unicode - startChar) : (int)startGlyph;
                    }
                }
                return 0;
            }
            return 0;
        }

        // C: stbtt_GetCodepointHMetrics
        public readonly void GetCodepointHMetrics(int codepoint, out int advanceWidth, out int leftSideBearing)
        {
            int glyph = FindGlyphIndex(codepoint);
            if (glyph < numberOfHMetrics)
            {
                advanceWidth = S16(hmtx + 4 * glyph);
                leftSideBearing = S16(hmtx + 4 * glyph + 2);
            }
            else
            {
                advanceWidth = S16(hmtx + 4 * (numberOfHMetrics - 1));
                leftSideBearing = S16(hmtx + 4 * numberOfHMetrics + 2 * (glyph - numberOfHMetrics));
            }
        }
    }

    // C fontstash structs (fontstash.h), CPU only: no render callbacks except a
    // renderDraw that captures the quad of the glyph just drawn.
    [StructLayout(LayoutKind.Sequential)]
    private struct FONSparams
    {
        public int width, height;
        public byte flags;
        public void* userPtr;
        public delegate* unmanaged<void*, int, int, int> renderCreate;
        public delegate* unmanaged<void*, int, int, int> renderResize;
        public delegate* unmanaged<void*, int*, byte*, void> renderUpdate;
        public delegate* unmanaged<void*, float*, float*, uint*, int, void> renderDraw;
        public delegate* unmanaged<void*, void> renderDelete;
    }

    private const byte FONS_ZERO_TOPLEFT = 1;
    private const int FONS_ALIGN_LEFT = 1 << 0;
    private const int FONS_ALIGN_BASELINE = 1 << 6;

    // fontstash's atlas only stages one glyph at a time before it is copied out,
    // but it keeps every glyph it rasterized, so it has to hold all 95.
    private const int RASTER_ATLAS_DIM = 1024;

    // Quad bounds captured from the last renderDraw call.
    private static float s_capX0, s_capY0, s_capX1, s_capY1, s_capS0, s_capT0;
    private static int s_capVerts;

    [UnmanagedCallersOnly]
    private static void CaptureRenderDraw(void* uptr, float* verts, float* tcoords, uint* colors, int nverts)
    {
        if (nverts < 6)
            return;
        // One glyph = two triangles. Take the bounds so the vertex order does not matter.
        float x0 = verts[0], y0 = verts[1], x1 = verts[0], y1 = verts[1];
        float s0 = tcoords[0], t0 = tcoords[1];
        for (int i = 1; i < 6; ++i)
        {
            x0 = MathF.Min(x0, verts[i * 2]);
            y0 = MathF.Min(y0, verts[i * 2 + 1]);
            x1 = MathF.Max(x1, verts[i * 2]);
            y1 = MathF.Max(y1, verts[i * 2 + 1]);
            s0 = MathF.Min(s0, tcoords[i * 2]);
            t0 = MathF.Min(t0, tcoords[i * 2 + 1]);
        }
        s_capX0 = x0;
        s_capY0 = y0;
        s_capX1 = x1;
        s_capY1 = y1;
        s_capS0 = s0;
        s_capT0 = t0;
        s_capVerts = nverts;
    }

    // C: stbtt_GetCodepointBitmap through fontstash. fontstash rasterizes each glyph
    // with stbtt_MakeGlyphBitmap at stbtt_ScaleForPixelHeight(size) into its own
    // atlas with 2 px of padding, and its quad (drawn at pen 0, baseline 0) is the
    // bitmap box grown by one pixel, so the box and the bitmap fall out of the quad.
    private struct GlyphRasterizer
    {
        private IntPtr stash;
        private int font;

        public static bool Init(byte* fontData, int fontSize, float pixelHeight, out GlyphRasterizer r)
        {
            r = default;
            FONSparams prm = default;
            prm.width = RASTER_ATLAS_DIM;
            prm.height = RASTER_ATLAS_DIM;
            prm.flags = FONS_ZERO_TOPLEFT;
            prm.renderDraw = &CaptureRenderDraw;
            r.stash = fonsCreateInternal((IntPtr)(&prm));
            if (r.stash == IntPtr.Zero)
                return false;
            // freeData = 0: the bytes belong to Fonts and live as long as the program.
            r.font = fonsAddFontMem(r.stash, "world_text", fontData, fontSize, 0);
            if (r.font < 0)
            {
                r.Shutdown();
                return false;
            }
            fonsSetFont(r.stash, r.font);
            fonsSetSize(r.stash, pixelHeight);
            fonsSetBlur(r.stash, 0.0f);
            fonsSetSpacing(r.stash, 0.0f);
            fonsSetAlign(r.stash, FONS_ALIGN_LEFT | FONS_ALIGN_BASELINE);
            return true;
        }

        public void Shutdown()
        {
            if (stash != IntPtr.Zero)
            {
                fonsDeleteInternal(stash);
                stash = IntPtr.Zero;
            }
        }

        // Returns false for an empty glyph box (space), like stbtt_GetCodepointSDF.
        // bitmap points into fontstash's atlas, valid until the next call.
        public readonly bool RasterizeCodepoint(int codepoint, out byte* bitmap, out int stride, out int bw, out int bh, out int bxoff,
            out int byoff)
        {
            bitmap = null;
            stride = 0;
            bw = bh = bxoff = byoff = 0;

            s_capVerts = 0;
            fonsDrawText(stash, 0.0f, 0.0f, ((char)codepoint).ToString(), null!);
            if (s_capVerts < 6)
                return false;

            int texW = 0, texH = 0;
            byte* tex = fonsGetTextureData(stash, ref texW, ref texH);
            if (tex == null)
                return false;

            int qw = (int)MathF.Round(s_capX1 - s_capX0);
            int qh = (int)MathF.Round(s_capY1 - s_capY0);
            bw = qw - 2;
            bh = qh - 2;
            if (bw <= 0 || bh <= 0)
                return false;
            bxoff = (int)MathF.Round(s_capX0) + 1;
            byoff = (int)MathF.Round(s_capY0) + 1;
            int ax = (int)MathF.Round(s_capS0 * (float)texW) + 1;
            int ay = (int)MathF.Round(s_capT0 * (float)texH) + 1;
            bitmap = tex + (nuint)ay * (nuint)texW + (nuint)ax;
            stride = texW;
            return true;
        }
    }
}
