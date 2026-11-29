// SPDX-License-Identifier: MIT
// Port addition (WebGL2 only). WebGL2 has no storage buffers, so the web build feeds every per-instance stream the
// renderer keeps in a storage buffer on the other backends through a vertex buffer with
// SG_VERTEXSTEP_PER_INSTANCE instead. The C# instance arrays and their layouts are unchanged: each float4 row of an
// instance struct is one vertex attribute of the shaders/web/*_web.glsl variants, declared in struct order so the
// attribute locations are consecutive. WebGL2 has no base instance either: a draw that starts at instance K binds
// the buffer at byte offset K * stride (vertex_buffer_offsets) instead of setting ub_draw.inst_base.

#if WEB || __ANDROID__
using static Sokol.SG.sg_filter;
using static Sokol.SG.sg_vertex_format;
using static Sokol.SG.sg_vertex_step;
using static Sokol.SG.sg_wrap;

namespace Box3DSamples;

public static unsafe class WebInstancing
{
    // Vertex buffer slot of the instance stream when the pipeline also has per-vertex data (slot 0).
    public const int INSTANCE_SLOT = 1;

    /// <summary>A stream-update vertex buffer that replaces a storage buffer of the same size.</summary>
    public static sg_buffer MakeInstanceBuffer(nuint size, string label)
    {
        sg_buffer_desc desc = default;
        desc.usage.vertex_buffer = true;
        desc.usage.stream_update = true;
        desc.size = size;
        desc.label = label;
        return sg_make_buffer(in desc);
    }

    /// <summary>
    /// Declares `count` consecutive float4 per-instance attributes (first at `firstAttr`) read from vertex buffer
    /// `bufferIndex` with the instance struct's stride.
    /// </summary>
    public static void AddInstanceAttrs(ref sg_pipeline_desc desc, int bufferIndex, int stride, int firstAttr, int count)
    {
        desc.layout.buffers[bufferIndex].stride = stride;
        desc.layout.buffers[bufferIndex].step_func = SG_VERTEXSTEP_PER_INSTANCE;
        for (int k = 0; k < count; ++k)
        {
            desc.layout.attrs[firstAttr + k].format = SG_VERTEXFORMAT_FLOAT4;
            desc.layout.attrs[firstAttr + k].buffer_index = bufferIndex;
            desc.layout.attrs[firstAttr + k].offset = 16 * k;
        }
    }

    /// <summary>Point-clamp sampler for textures read with texelFetch / at texel centers (unfilterable float).</summary>
    public static sg_sampler MakeNearestSampler(string label)
    {
        sg_sampler_desc desc = default;
        desc.min_filter = SG_FILTER_NEAREST;
        desc.mag_filter = SG_FILTER_NEAREST;
        desc.mipmap_filter = SG_FILTER_NEAREST;
        desc.wrap_u = SG_WRAP_CLAMP_TO_EDGE;
        desc.wrap_v = SG_WRAP_CLAMP_TO_EDGE;
        desc.wrap_w = SG_WRAP_CLAMP_TO_EDGE;
        desc.label = label;
        return sg_make_sampler(in desc);
    }
}
#endif
