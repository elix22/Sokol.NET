// GENERATED for the WebGL2 (glsl300es) build from shapes/shadow_caster_cube.glsl by make_web_shaders.py - edit the original, then regenerate.
// WebGL2 has no storage buffers: the per-instance struct arrives as per-instance vertex attributes
// (SG_VERTEXSTEP_PER_INSTANCE). The draw's first instance is a vertex-buffer byte offset set by the
// renderer, so inst_base is not added here (it stays referenced so the ub_draw block and its C# struct
// keep their layout). WebGL2 also has no glClipControl: depth writes and shadow compares map the
// [0,1] clip depth to GL's window depth (z * 0.5 + 0.5).

// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT

// Shadow caster for cubes. Depth-only, no fragment output, the
// pipeline runs with color_count=0 and writes only into the cascade's
// depth attachment.
//
// Shares the cube instance buffer layout with cube.glsl: each instance is
// a 3x4 row-major affine plus PBR material data (base_color + material are
// unused here but kept in the layout so one storage buffer feeds both
// pipelines without any repacking, struct stride MUST match the lit
// pipeline's, otherwise indexing breaks).
//
// Shadow space is standard Z (0 near = closer to light, 1 far). The light
// matrix uploaded as ub_frame.light_view_proj is constructed with
// an orthographic projection and mat4LookAt on the C side, which already
// produces the correct convention. No reverse-Z swap.
//
// `@module shadow_cube` keeps the generated symbols (shadow_cube_*) out
// collision with the lit cube pipeline's symbols.

#pragma sokol @module shadow_cube

#pragma sokol @ctype mat4 Mat4
#pragma sokol @ctype vec4 Vec4
#pragma sokol @ctype vec3 b3Vec3
#pragma sokol @ctype vec2 b3Vec2

#pragma sokol @vs vs

layout( binding = 0 ) uniform ub_frame
{
	mat4 light_view_proj;
};

// per-draw offset. Opaque draws set inst_base.x = 0, transparent
// draws (per the SHADOW_FULL flag) pick one instance at a time from the
// transparent arena.
layout( binding = 2 ) uniform ub_draw
{
	ivec4 inst_base;
};

struct cube_instance
{
	vec4 xform_row0;
	vec4 xform_row1;
	vec4 xform_row2;
	vec4 base_color; // unused in caster, present so layout matches lit pipeline
	vec4 material;	 // unused in caster, present so layout matches lit pipeline
};


in vec3 in_pos;

// per-instance attributes (one vertex-buffer slot, step per instance), in cube_instance field order
in vec4 inst_xform_row0;
in vec4 inst_xform_row1;
in vec4 inst_xform_row2;
in vec4 inst_base_color;
in vec4 inst_material;

void main()
{
	cube_instance inst = cube_instance( inst_xform_row0, inst_xform_row1, inst_xform_row2, inst_base_color, inst_material );
	vec4 local_pos = vec4( in_pos, 1.0 );
	vec3 world_pos =
		vec3( dot( inst.xform_row0, local_pos ), dot( inst.xform_row1, local_pos ), dot( inst.xform_row2, local_pos ) );
	gl_Position = light_view_proj * vec4( world_pos, 1.0 );
	// keeps ub_draw (inst_base) in the reflection: never taken, inst_base.x is a first-instance index
	if ( inst_base.x < 0 )
	{
		gl_Position = vec4( 0.0 );
	}
}
#pragma sokol @end

#pragma sokol @fs fs
// Empty FS: pipeline is created with color_count = 0. The rasterizer
// generates depth values from gl_Position, nothing else gets written.
void main()
{
}
#pragma sokol @end

#pragma sokol @program caster vs fs
