// world3d.glsl - the showcase's 3D scene (scene 12): lit, coloured boxes and ground, with a little fog. The Anim2D
// skeletons are drawn into the same pass afterwards, depth-tested against this.
@ctype mat4 System.Numerics.Matrix4x4
@ctype vec4 System.Numerics.Vector4

@vs world_vs
layout(binding=0) uniform world_params {
    mat4 view_proj;
    mat4 model;
    vec4 eye;          // xyz: the camera
};

in vec3 pos;
in vec3 normal;
in vec4 color0;

out vec3 v_normal;
out vec4 v_color;
out float v_dist;

void main()
{
    vec4 w = model * vec4(pos, 1.0);
    gl_Position = view_proj * w;
    v_normal = normalize((model * vec4(normal, 0.0)).xyz);
    v_color = color0;
    v_dist = length(w.xyz - eye.xyz);
}
@end

@fs world_fs
in vec3 v_normal;
in vec4 v_color;
in float v_dist;
out vec4 frag_color;

void main()
{
    vec3 sun = normalize(vec3(0.45, 0.8, 0.35));
    float light = 0.45 + 0.55 * max(dot(normalize(v_normal), sun), 0.0);
    vec3 c = v_color.rgb * light;
    float fog = clamp((v_dist - 12.0) / 28.0, 0.0, 0.75);
    frag_color = vec4(mix(c, vec3(0.62, 0.74, 0.86), fog), 1.0);
}
@end

@program world world_vs world_fs
