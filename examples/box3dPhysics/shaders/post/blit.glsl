// SPDX-License-Identifier: MIT
// Upscale blit for the reduced-resolution render path (phones): the finished frame, rendered offscreen at a fraction
// of the swapchain size, is stretched onto the swapchain with linear filtering. Same fullscreen triangle and UV flip
// as tonemap.glsl.

#pragma sokol @module blit
#pragma sokol @ctype vec4 Vec4

#pragma sokol @vs vs
out vec2 v_uv;

void main()
{
	vec2 ndc = vec2( float( ( gl_VertexIndex << 1 ) & 2 ), float( gl_VertexIndex & 2 ) ) * 2.0 - 1.0;
	v_uv = ndc * 0.5 + 0.5;
	gl_Position = vec4( ndc, 0.0, 1.0 );
}
#pragma sokol @end

#pragma sokol @fs fs
layout( binding = 0 ) uniform ub_blit
{
	// .y = +1 on GL backends, -1 where render targets are stored top-down (Metal, D3D)
	vec4 prms;
};

layout( binding = 0 ) uniform texture2D tex_src;
layout( binding = 0 ) uniform sampler smp_src;

in vec2 v_uv;
out vec4 out_color;

void main()
{
	float sampleY = ( prms.y > 0.0 ) ? v_uv.y : ( 1.0 - v_uv.y );
	out_color = vec4( texture( sampler2D( tex_src, smp_src ), vec2( v_uv.x, sampleY ) ).rgb, 1.0 );
}
#pragma sokol @end

#pragma sokol @program prog vs fs
