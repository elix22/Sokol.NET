// skeleton.glsl - Anim2D skeleton batches (Render/SkeletonRenderer.cs).
// Vertices are already in world space; the game's view-projection matrix places them.
// Textures are premultiplied. Two-colour tint: the texel's brightness picks a colour between the dark and the
// light colour. With the dark colour black this is ordinary tinting. The dark colour's alpha is 1 for normal
// blending and 0 for additive, which zeroes the output alpha so the same blend state adds.

@vs skel_vs

layout(binding=0) uniform skel_params {
    mat4 view_proj;
};

in vec2 pos;
in vec2 uv;
in vec4 light;
in vec4 dark;

out vec2 v_uv;
out vec4 v_light;
out vec4 v_dark;

void main()
{
    gl_Position = view_proj * vec4(pos, 0.0, 1.0);
    v_uv = uv;
    v_light = light;
    v_dark = dark;
}

@end

@fs skel_fs

layout(binding=0) uniform texture2D skel_tex;
layout(binding=0) uniform sampler skel_smp;

in vec2 v_uv;
in vec4 v_light;
in vec4 v_dark;
out vec4 frag_color;

void main()
{
    vec4 p = texture(sampler2D(skel_tex, skel_smp), v_uv);
    vec3 rgb = (v_dark.rgb * p.a + p.rgb * (v_light.rgb - v_dark.rgb)) * v_light.a;
    frag_color = vec4(rgb, p.a * v_light.a * v_dark.a);
}

@end

@program skel skel_vs skel_fs
