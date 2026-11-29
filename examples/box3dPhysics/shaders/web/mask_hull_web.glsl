// GENERATED for the WebGL2 (glsl300es) build from post/mask_hull.glsl by make_web_shaders.py - edit the original, then regenerate.
// WebGL2 has no storage buffers: the per-instance struct arrives as per-instance vertex attributes
// (SG_VERTEXSTEP_PER_INSTANCE). The draw's first instance is a vertex-buffer byte offset set by the
// renderer, so inst_base is not added here (it stays referenced so the ub_draw block and its C# struct
// keep their layout). WebGL2 also has no glClipControl: depth writes and shadow compares map the
// [0,1] clip depth to GL's window depth (z * 0.5 + 0.5).

// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT

// Highlight mask, convex hull (triangle-rasterized).
//
// Same vertex math as depth_only_geom (transform + per-instance scale), but the
// FS just emits the highlight kind into the R8_UINT mask. Rasterized depth
// is correct as-is, no gl_FragDepth write. Pipeline depth-tests GREATER_EQUAL
// against the prepass depth.

#pragma sokol @module mask_hull

#pragma sokol @ctype mat4 Mat4
#pragma sokol @ctype vec4 Vec4
#pragma sokol @ctype vec3 b3Vec3

#pragma sokol @vs vs

layout( binding = 0 ) uniform ub_frame
{
	mat4 view_proj;
};

layout( binding = 2 ) uniform ub_draw
{
	ivec4 inst_base; // .x = base index into the hull-mask instance array
};

struct instance
{
	vec4 xform_row0;
	vec4 xform_row1;
	vec4 xform_row2;
	vec4 scale_kind; // .xyz = per-instance scale, .w = highlight kind
};


// Position-only input. The shared geom vbo carries position+normal
// (stride 24 bytes), but the mask FS only needs world position. We
// don't declare an `in_normal` attribute so the GL linker doesn't strip
// it and warn. The C-side pipeline desc skips the in_normal binding to
// match.
in vec3 in_pos;

// per-instance attributes (one vertex-buffer slot, step per instance), in instance field order
in vec4 inst_xform_row0;
in vec4 inst_xform_row1;
in vec4 inst_xform_row2;
in vec4 inst_scale_kind;

flat out float v_kind;

void main()
{
	instance inst = instance( inst_xform_row0, inst_xform_row1, inst_xform_row2, inst_scale_kind );

	vec3 scaled_pos = in_pos * inst.scale_kind.xyz;
	vec4 local_pos = vec4( scaled_pos, 1.0 );
	vec3 world_pos =
		vec3( dot( inst.xform_row0, local_pos ), dot( inst.xform_row1, local_pos ), dot( inst.xform_row2, local_pos ) );

	v_kind = inst.scale_kind.w;
	gl_Position = view_proj * vec4( world_pos, 1.0 );
	// keeps ub_draw (inst_base) in the reflection: never taken, inst_base.x is a first-instance index
	if ( inst_base.x < 0 )
	{
		gl_Position = vec4( 0.0 );
	}
}
#pragma sokol @end

#pragma sokol @fs fs

flat in float v_kind;

layout( location = 0 ) out vec4 out_kind;

void main()
{
	// R8 UNORM mask: 1.0=hover, 2.0=select -> 0.5, 1.0.
	out_kind = vec4( v_kind * 0.5, 0.0, 0.0, 1.0 );
}
#pragma sokol @end

#pragma sokol @program prog vs fs
