// SPDX-License-Identifier: MIT
// Reduced-resolution rendering for phones and tablets (not in the native samples, which target desktop GPUs).
// The whole 3D frame - scene, transparency, edges, highlight, tone map, overlays, world text - is rendered offscreen at
// a fraction of the swapchain size through the existing RenderFrameOffscreen path (so every screen-space pass sees one
// consistent viewport), then one linear blit stretches it onto the swapchain. The GUI is drawn afterwards at full
// resolution, so text and controls stay sharp.

using static Sokol.SG.sg_load_action;
using static Sokol.SG.sg_backend;
using BlitSh = blit_shader_cs_blit.Shaders;

namespace Box3DSamples;

public static unsafe partial class Renderer
{
    static float s_renderScale = 1.0f;
    internal static bool s_offscreenNoCommit;

    static sg_image s_scaledImg;
    static sg_view s_scaledAtt, s_scaledTex;
    static sg_sampler s_scaledSmp;
    static sg_shader s_blitShader;
    static sg_pipeline s_blitPip;
    static sg_pixel_format s_blitColor, s_blitDepth;
    static int s_scaledW, s_scaledH;
    static sg_pixel_format s_scaledFmt;

    /// <summary>Fraction of the swapchain size the 3D frame renders at (0.25 .. 1).</summary>
    public static void SetRenderScale(float scale) => s_renderScale = Math.Clamp(scale, 0.25f, 1.0f);
    public static float GetRenderScale() => s_renderScale;

    /// <summary>RenderFrame, or at less than full scale: render offscreen small and blit up.</summary>
    public static void RenderFrameScaled(in sg_swapchain swapChain, in FrameInput frame)
    {
        if (s_renderScale >= 0.999f)
        {
            RenderFrame(in swapChain, in frame);
            return;
        }

        int w = Math.Max(16, (int)(swapChain.width * s_renderScale));
        int h = Math.Max(16, (int)(swapChain.height * s_renderScale));
        EnsureScaledTarget(w, h, swapChain.color_format);

        sg_attachments att = default;
        att.colors[0] = s_scaledAtt;
        s_offscreenNoCommit = true;
        RenderFrameOffscreen(in att, s_scaledFmt, w, h, in frame);
        s_offscreenNoCommit = false;

        // The camera state other code reads (screen text, picking helpers) stays in swapchain pixels.
        s_gfx.cameraState.viewportW = swapChain.width;
        s_gfx.cameraState.viewportH = swapChain.height;

        sg_pass pass = default;
        pass.action.colors[0].load_action = SG_LOADACTION_DONTCARE;
        pass.swapchain = swapChain;
        Blit(in pass, swapChain.color_format, swapChain.depth_format);
    }

    /// <summary>The scaled path into an offscreen attachment set (in-app screenshots of what the screen shows).</summary>
    public static void RenderFrameScaledInto(in sg_attachments target, sg_pixel_format color, int width, int height, in FrameInput frame)
    {
        int w = Math.Max(16, (int)(width * s_renderScale));
        int h = Math.Max(16, (int)(height * s_renderScale));
        EnsureScaledTarget(w, h, color);
        sg_attachments att = default;
        att.colors[0] = s_scaledAtt;
        s_offscreenNoCommit = true;
        RenderFrameOffscreen(in att, s_scaledFmt, w, h, in frame);
        s_offscreenNoCommit = false;
        s_gfx.cameraState.viewportW = width;
        s_gfx.cameraState.viewportH = height;
        sg_pass pass = default;
        pass.action.colors[0].load_action = SG_LOADACTION_DONTCARE;
        pass.attachments = target;
        Blit(in pass, color, SG_PIXELFORMAT_NONE);
    }

    static void Blit(in sg_pass pass, sg_pixel_format color, sg_pixel_format depth)
    {
        EnsureBlitPipeline(color, depth);
        sg_begin_pass(in pass);
        sg_apply_pipeline(s_blitPip);
        sg_bindings bind = default;
        bind.views[BlitSh.VIEW_blit_tex_src] = s_scaledTex;
        bind.samplers[BlitSh.SMP_blit_smp_src] = s_scaledSmp;
        sg_apply_bindings(in bind);
        sg_backend backend = sg_query_backend();
        float uvYSign = (backend == SG_BACKEND_GLCORE || backend == SG_BACKEND_GLES3) ? 1.0f : -1.0f;
        BlitSh.blit_ub_blit_t ub = default;
        ub.prms = MakeVec4(0f, uvYSign, 0f, 0f);
        sg_apply_uniforms(BlitSh.UB_blit_ub_blit, new sg_range { ptr = &ub, size = (nuint)sizeof(BlitSh.blit_ub_blit_t) });
        sg_draw(0, 3, 1);
        sg_end_pass();
    }

    static void EnsureScaledTarget(int w, int h, sg_pixel_format format)
    {
        if (s_scaledImg.id != 0 && s_scaledW == w && s_scaledH == h && s_scaledFmt == format) return;
        DestroyScaledTarget();
        s_scaledW = w;
        s_scaledH = h;
        s_scaledFmt = format;
        s_scaledImg = sg_make_image(new sg_image_desc
        {
            width = w,
            height = h,
            pixel_format = format,
            sample_count = 1,
            usage = { color_attachment = true },
        });
        s_scaledAtt = sg_make_view(new sg_view_desc { color_attachment = { image = s_scaledImg } });
        s_scaledTex = sg_make_view(new sg_view_desc { texture = { image = s_scaledImg } });
        if (s_scaledSmp.id == 0)
        {
            s_scaledSmp = sg_make_sampler(new sg_sampler_desc
            {
                min_filter = sg_filter.SG_FILTER_LINEAR,
                mag_filter = sg_filter.SG_FILTER_LINEAR,
                wrap_u = sg_wrap.SG_WRAP_CLAMP_TO_EDGE,
                wrap_v = sg_wrap.SG_WRAP_CLAMP_TO_EDGE,
            });
        }
    }

    static void DestroyScaledTarget()
    {
        if (s_scaledTex.id != 0) sg_destroy_view(s_scaledTex);
        if (s_scaledAtt.id != 0) sg_destroy_view(s_scaledAtt);
        if (s_scaledImg.id != 0) sg_destroy_image(s_scaledImg);
        s_scaledTex = s_scaledAtt = default;
        s_scaledImg = default;
        s_scaledW = s_scaledH = 0;
    }

    static void EnsureBlitPipeline(sg_pixel_format color, sg_pixel_format depth)
    {
        if (s_blitPip.id != 0 && s_blitColor == color && s_blitDepth == depth) return;
        if (s_blitShader.id == 0) s_blitShader = sg_make_shader(BlitSh.blit_prog_shader_desc(sg_query_backend()));
        if (s_blitPip.id != 0) sg_destroy_pipeline(s_blitPip);
        sg_pipeline_desc pd = default;
        pd.shader = s_blitShader;
        pd.colors[0].pixel_format = color;
        pd.depth.pixel_format = depth;
        pd.depth.compare = sg_compare_func.SG_COMPAREFUNC_ALWAYS;
        pd.depth.write_enabled = false;
        s_blitPip = sg_make_pipeline(in pd);
        s_blitColor = color;
        s_blitDepth = depth;
    }

    /// <summary>Frees the scaled-path resources (ShutdownRenderer).</summary>
    internal static void ShutdownRenderScale()
    {
        DestroyScaledTarget();
        if (s_scaledSmp.id != 0) sg_destroy_sampler(s_scaledSmp);
        if (s_blitPip.id != 0) sg_destroy_pipeline(s_blitPip);
        if (s_blitShader.id != 0) sg_destroy_shader(s_blitShader);
        s_scaledSmp = default;
        s_blitPip = default;
        s_blitShader = default;
    }
}
