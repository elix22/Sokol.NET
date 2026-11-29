// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/gfx/highlight_target.h / highlight_target.c.
// Single-sample R8 UNORM highlight mask image at scene resolution.

namespace Box3DSamples;

public static unsafe partial class HighlightTarget
{
    private struct HighlightTargetState
    {
        public int width;
        public int height;
        public sg_image image;
        public sg_view attachView;
        public sg_view sampleView;
        public bool ready;
    }

    private static HighlightTargetState s_ht;

    private static void destroyTargets()
    {
        if (s_ht.sampleView.id != 0)
        {
            sg_destroy_view(s_ht.sampleView);
            s_ht.sampleView.id = 0;
        }
        if (s_ht.attachView.id != 0)
        {
            sg_destroy_view(s_ht.attachView);
            s_ht.attachView.id = 0;
        }
        if (s_ht.image.id != 0)
        {
            sg_destroy_image(s_ht.image);
            s_ht.image.id = 0;
        }
    }

    public static void InitHighlightTarget()
    {
        s_ht.width = 0;
        s_ht.height = 0;
        s_ht.ready = true;
    }

    public static void ShutdownHighlightTarget()
    {
        if (!s_ht.ready)
            return;
        destroyTargets();
        s_ht.width = 0;
        s_ht.height = 0;
        s_ht.ready = false;
    }

    // Resize to (width, height) if changed. No-op when stable.
    public static void ResizeHighlightTarget(int width, int height)
    {
        if (!s_ht.ready || width <= 0 || height <= 0)
            return;
        if (width == s_ht.width && height == s_ht.height && s_ht.image.id != 0)
            return;

        destroyTargets();
        s_ht.width = width;
        s_ht.height = height;

        sg_image_desc idesc = default;
        idesc.usage.color_attachment = true;
        idesc.width = width;
        idesc.height = height;
        idesc.pixel_format = SG_PIXELFORMAT_R8;
        idesc.sample_count = 1;
        idesc.label = "highlight_mask";
        s_ht.image = sg_make_image(idesc);

        sg_view_desc avdesc = default;
        avdesc.color_attachment.image = s_ht.image;
        avdesc.label = "highlight_mask_attach";
        s_ht.attachView = sg_make_view(avdesc);

        sg_view_desc svdesc = default;
        svdesc.texture.image = s_ht.image;
        svdesc.label = "highlight_mask_sample";
        s_ht.sampleView = sg_make_view(svdesc);
    }

    // Color-attachment view over the mask image. Bound by the highlight_mask pass.
    public static sg_view GetHighlightTargetMaskAttachView()
    {
        return s_ht.attachView;
    }

    // Texture-sample view over the mask image. Bound by the highlight_outline pass.
    public static sg_view GetHighlightTargetMaskSampleView()
    {
        return s_ht.sampleView;
    }
}
