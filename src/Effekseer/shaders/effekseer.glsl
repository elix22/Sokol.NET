// effekseer.glsl - draws Effekseer's CPU renderer output (src/Effekseer/EffekseerRenderer.cs) on every sokol back end.
// A port of the plugin's fixed shaders (EffekseerForUnity, MIT, Effekseer Project: Materials/EffekseerShader*.cginc):
// the same maths, read from vertex attributes instead of structured buffers so it runs on GLES3 and WebGL2.
//
// Programs: sprite_* (4 vertices a quad, from the stride buffers) and model_* (instanced model meshes) for each material:
//   unlit, lit (normal map + one directional light), dist (background distortion), and the advanced ones (alpha texture,
//   UV distortion, blend texture, flipbook blending, falloff, edge, alpha threshold): adunlit, adlit, addist.
// Model instances are packed by the renderer (3 matrix columns, uv rect, colour, then the advanced rects) and model
// vertices as pos+u, normal+v, binormal, tangent, colour, so even the advanced lit model stays within 16 attributes.

@ctype mat4 System.Numerics.Matrix4x4
@ctype vec4 System.Numerics.Vector4

// ---- uniforms ---------------------------------------------------------------------------------------------------------

@block vs_uniforms
layout(binding=0) uniform efk_vs_params {
    mat4 view_proj;
    vec4 uv_inversed;     // x + y * v: (0, 1) keeps texture coordinates (sokol samples row 0 at v = 0)
    vec4 flipbook1;       // x enable, y loop type, z divide x, w divide y
    vec4 flipbook2;       // xy one size, zw offset
};
@end

@block fs_uniforms
layout(binding=1) uniform efk_fs_params {
    vec4 light_dir;
    vec4 light_color;
    vec4 light_ambient;
    vec4 fb_param;        // x enable, y interpolation type (1 = blend the next frame)
    vec4 uvdist_param;    // x intensity, y blend intensity, zw uv inversed
    vec4 blend_param;     // x blend type
    vec4 camera_front;
    vec4 falloff_param;   // x enable, y colour blend type, z pow
    vec4 falloff_begin;
    vec4 falloff_end;
    vec4 emissive;        // x scaling
    vec4 edge_color;
    vec4 edge_param;      // x threshold, y colour scaling
    vec4 dist_scale;      // x distortion intensity
    vec4 uv_inversed_back;// screen v of the background: (1, -1) on GL back ends, (0, 1) elsewhere
    vec4 misc;            // x: convert colour space (1 = the textures are sRGB, the target linear)
};
@end

// ---- shared functions ---------------------------------------------------------------------------------------------------

@block flipbook_vs
vec2 fb_origin(vec2 uv, float index, float divx, vec2 one, vec2 offs) {
    vec2 di = vec2(mod(floor(index), divx), floor(floor(index) / divx));
    return uv - (di * one + offs);
}
vec2 fb_for_index(vec2 origin, float index, float divx, vec2 one, vec2 offs) {
    vec2 di = vec2(mod(floor(index), divx), floor(floor(index) / divx));
    return origin + di * one + offs;
}
// rate: x of the next frame; returns the next frame's uv (as ApplyFlipbookVS)
vec2 apply_flipbook(out float rate, float fb_index, vec2 uv) {
    rate = 0.0;
    vec2 next_uv = vec2(0.0);
    if (flipbook1.x > 0.0) {
        rate = fract(fb_index);
        float index = floor(fb_index);
        float next_index = index + 1.0;
        float count = flipbook1.z * flipbook1.w;
        if (flipbook1.y == 0.0) {
            if (next_index >= count) { next_index = count - 1.0; index = count - 1.0; }
        } else if (flipbook1.y == 1.0) {
            index = mod(index, count);
            next_index = mod(next_index, count);
        } else if (flipbook1.y == 2.0) {
            bool rev = mod(floor(index / count), 2.0) == 1.0;
            index = mod(index, count);
            if (rev) index = count - 1.0 - floor(index);
            rev = mod(floor(next_index / count), 2.0) == 1.0;
            next_index = mod(next_index, count);
            if (rev) next_index = count - 1.0 - floor(next_index);
        }
        vec2 plain = uv;
        plain.y = uv_inversed.x + uv_inversed.y * plain.y;
        vec2 origin = fb_origin(plain, index, flipbook1.z, flipbook2.xy, flipbook2.zw);
        next_uv = fb_for_index(origin, next_index, flipbook1.z, flipbook2.xy, flipbook2.zw);
        next_uv.y = uv_inversed.x + uv_inversed.y * next_uv.y;
    }
    return next_uv;
}
float inv_v(float v) { return uv_inversed.x + uv_inversed.y * v; }
@end

@block color_space_fs
vec3 srgb_to_linear(vec3 c) { return min(c, c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878)); }
vec3 linear_to_srgb(vec3 c) { return max(1.055 * pow(max(abs(c), vec3(1.192092896e-07)), vec3(0.416666667)) - 0.055, vec3(0.0)); }
vec4 from_srgb_tex(vec4 c) { return misc.x != 0.0 ? vec4(linear_to_srgb(c.rgb), c.a) : c; }
vec4 to_screen(vec4 c) { return misc.x != 0.0 ? vec4(srgb_to_linear(c.rgb), c.a) : c; }
@end

@block advanced_fs
vec2 uv_distortion_offset(vec4 sampled) {
    vec2 o = sampled.rg * 2.0 - 1.0;
    o.y *= -1.0;
    o.y = uvdist_param.z + uvdist_param.w * o.y;
    return o;
}
void apply_texture_blending(inout vec4 dst, vec4 blend, float type) {
    if (type == 0.0) dst.rgb = blend.a * blend.rgb + (1.0 - blend.a) * dst.rgb;
    else if (type == 1.0) dst.rgb += blend.rgb * blend.a;
    else if (type == 2.0) dst.rgb -= blend.rgb * blend.a;
    else if (type == 3.0) dst.rgb *= blend.rgb * blend.a;
}
@end

@block distortion_fs
// the background seen through the texel's offset along the projected tangent and binormal
vec3 distorted_background(vec4 texel, vec4 color, vec4 posp, vec4 projt, vec4 projb) {
    vec2 pos = posp.xy / posp.w;
    vec2 pos_r = projt.xy / projt.w;
    vec2 pos_u = projb.xy / projb.w;
    float xs = (texel.x * 2.0 - 1.0) * color.x * dist_scale.x;
    float ys = (texel.y * 2.0 - 1.0) * color.y * dist_scale.x;
    vec2 uv = pos + (pos_r - pos) * xs + (pos_u - pos) * ys;
    uv.x = (uv.x + 1.0) * 0.5;
    uv.y = 1.0 - (uv.y + 1.0) * 0.5;
    uv.y = uv_inversed_back.x + uv_inversed_back.y * uv.y;
    return texture(sampler2D(back_tex, back_smp), uv).rgb;
}
@end

// ---- sprite vertex shaders (vertex buffer 0: the stride buffer; 1: the advanced data) --------------------------------

@vs sprite_unlit_vs
@include_block vs_uniforms
layout(location=0) in vec3 a_pos;
layout(location=1) in vec2 a_uv;
layout(location=2) in vec4 a_col;
layout(location=0) out vec4 v_color;
layout(location=1) out vec2 v_uv;
void main() {
    gl_Position = view_proj * vec4(a_pos, 1.0);
    v_color = a_col;
    v_uv = vec2(a_uv.x, uv_inversed.x + uv_inversed.y * a_uv.y);
}
@end

@vs sprite_lit_vs
@include_block vs_uniforms
layout(location=0) in vec3 a_pos;
layout(location=1) in vec4 a_col;
layout(location=2) in vec3 a_nrm;
layout(location=3) in vec3 a_tan;
layout(location=4) in vec2 a_uv1;
layout(location=0) out vec4 v_color;
layout(location=1) out vec2 v_uv;
layout(location=2) out vec3 v_n;
layout(location=3) out vec3 v_b;
layout(location=4) out vec3 v_t;
void main() {
    gl_Position = view_proj * vec4(a_pos, 1.0);
    v_color = a_col;
    v_uv = vec2(a_uv1.x, uv_inversed.x + uv_inversed.y * a_uv1.y);
    v_n = a_nrm;
    v_t = a_tan;
    v_b = cross(a_nrm, a_tan);
}
@end

@vs sprite_dist_vs
@include_block vs_uniforms
layout(location=0) in vec3 a_pos;
layout(location=1) in vec4 a_col;
layout(location=2) in vec3 a_nrm;
layout(location=3) in vec3 a_tan;
layout(location=4) in vec2 a_uv1;
layout(location=0) out vec4 v_color;
layout(location=1) out vec2 v_uv;
layout(location=5) out vec4 v_posp;
layout(location=6) out vec4 v_projt;
layout(location=7) out vec4 v_projb;
void main() {
    vec4 wp = vec4(a_pos, 1.0);
    gl_Position = view_proj * wp;
    v_color = a_col;
    v_uv = vec2(a_uv1.x, uv_inversed.x + uv_inversed.y * a_uv1.y);
    vec3 b = cross(a_nrm, a_tan);
    v_posp = gl_Position;
    v_projt = view_proj * (wp + vec4(a_tan, 0.0));
    v_projb = view_proj * (wp + vec4(b, 0.0));
}
@end

@block sprite_advanced_in
layout(location=5) in vec2 a_auv;
layout(location=6) in vec2 a_duv;
layout(location=7) in vec2 a_buv;
layout(location=8) in vec2 a_bauv;
layout(location=9) in vec2 a_bduv;
layout(location=10) in vec2 a_fb;     // x flipbook index and next rate, y alpha threshold
layout(location=8) out vec4 v_uvo;     // xy uv, z flipbook rate, w alpha threshold
layout(location=9) out vec4 v_adist;   // xy alpha uv, zw uv distortion uv
layout(location=10) out vec4 v_bad;     // xy blend alpha uv, zw blend uv distortion uv
layout(location=11) out vec4 v_bfb;     // xy blend uv, zw flipbook next uv
void sprite_advanced(vec2 uv) {
    v_uvo.xy = uv;
    v_adist = vec4(a_auv.x, inv_v(a_auv.y), a_duv.x, inv_v(a_duv.y));
    v_bad = vec4(a_bauv.x, inv_v(a_bauv.y), a_bduv.x, inv_v(a_bduv.y));
    float rate;
    vec2 next_uv = apply_flipbook(rate, a_fb.x, uv);
    v_bfb = vec4(a_buv.x, inv_v(a_buv.y), next_uv);
    v_uvo.z = rate;
    v_uvo.w = a_fb.y;
}
@end

@vs sprite_adunlit_vs
@include_block vs_uniforms
@include_block flipbook_vs
layout(location=0) in vec3 a_pos;
layout(location=1) in vec2 a_uv;
layout(location=2) in vec4 a_col;
@include_block sprite_advanced_in
layout(location=0) out vec4 v_color;
layout(location=2) out vec3 v_n;
void main() {
    gl_Position = view_proj * vec4(a_pos, 1.0);
    v_color = a_col;
    v_n = vec3(0.0);
    sprite_advanced(vec2(a_uv.x, inv_v(a_uv.y)));
}
@end

@vs sprite_adlit_vs
@include_block vs_uniforms
@include_block flipbook_vs
layout(location=0) in vec3 a_pos;
layout(location=1) in vec4 a_col;
layout(location=2) in vec3 a_nrm;
layout(location=3) in vec3 a_tan;
layout(location=4) in vec2 a_uv1;
@include_block sprite_advanced_in
layout(location=0) out vec4 v_color;
layout(location=2) out vec3 v_n;
layout(location=3) out vec3 v_b;
layout(location=4) out vec3 v_t;
void main() {
    gl_Position = view_proj * vec4(a_pos, 1.0);
    v_color = a_col;
    v_n = a_nrm;
    v_t = a_tan;
    v_b = cross(a_nrm, a_tan);
    sprite_advanced(vec2(a_uv1.x, inv_v(a_uv1.y)));
}
@end

@vs sprite_addist_vs
@include_block vs_uniforms
@include_block flipbook_vs
layout(location=0) in vec3 a_pos;
layout(location=1) in vec4 a_col;
layout(location=2) in vec3 a_nrm;
layout(location=3) in vec3 a_tan;
layout(location=4) in vec2 a_uv1;
@include_block sprite_advanced_in
layout(location=0) out vec4 v_color;
layout(location=5) out vec4 v_posp;
layout(location=6) out vec4 v_projt;
layout(location=7) out vec4 v_projb;
void main() {
    vec4 wp = vec4(a_pos, 1.0);
    gl_Position = view_proj * wp;
    v_color = a_col;
    vec3 b = cross(a_nrm, a_tan);
    v_posp = gl_Position;
    v_projt = view_proj * (wp + vec4(a_tan, 0.0));
    v_projb = view_proj * (wp + vec4(b, 0.0));
    sprite_advanced(vec2(a_uv1.x, inv_v(a_uv1.y)));
}
@end

// ---- model vertex shaders (buffer 0: the model's vertices; 1: one record a instance) ---------------------------------

@block model_in
layout(location=0) in vec4 a_pos_u;   // xyz position, w u
layout(location=1) in vec4 a_nrm_v;   // xyz normal, w v
layout(location=2) in vec4 a_bin;
layout(location=3) in vec4 a_tan;
layout(location=4) in vec4 a_col;
layout(location=5) in vec4 i_m0;      // the instance matrix's columns: world.x = dot(i_m0, (pos, 1))
layout(location=6) in vec4 i_m1;
layout(location=7) in vec4 i_m2;
layout(location=8) in vec4 i_uv;      // uv rect: xy offset, zw scale
layout(location=9) in vec4 i_col;
vec4 model_world(vec3 p) { vec4 q = vec4(p, 1.0); return vec4(dot(i_m0, q), dot(i_m1, q), dot(i_m2, q), 1.0); }
vec3 model_dir(vec3 d) { return normalize(vec3(dot(i_m0.xyz, d), dot(i_m1.xyz, d), dot(i_m2.xyz, d))); }
vec2 model_uv() { return vec2(a_pos_u.w * i_uv.z + i_uv.x, inv_v(a_nrm_v.w * i_uv.w + i_uv.y)); }
@end

@block model_advanced_in
layout(location=10) in vec4 i_auv;
layout(location=11) in vec4 i_duv;
layout(location=12) in vec4 i_buv;
layout(location=13) in vec4 i_bauv;
layout(location=14) in vec4 i_bduv;
layout(location=15) in vec4 i_fb;     // x flipbook index and next rate, y alpha threshold
layout(location=8) out vec4 v_uvo;
layout(location=9) out vec4 v_adist;
layout(location=10) out vec4 v_bad;
layout(location=11) out vec4 v_bfb;
void model_advanced(vec2 raw_uv, vec2 uv) {
    v_uvo.xy = uv;
    v_adist = vec4(raw_uv.x * i_auv.z + i_auv.x, inv_v(raw_uv.y * i_auv.w + i_auv.y),
                   raw_uv.x * i_duv.z + i_duv.x, inv_v(raw_uv.y * i_duv.w + i_duv.y));
    v_bad = vec4(raw_uv.x * i_bauv.z + i_bauv.x, inv_v(raw_uv.y * i_bauv.w + i_bauv.y),
                 raw_uv.x * i_bduv.z + i_bduv.x, inv_v(raw_uv.y * i_bduv.w + i_bduv.y));
    float rate;
    vec2 next_uv = apply_flipbook(rate, i_fb.x, uv);
    v_bfb = vec4(raw_uv.x * i_buv.z + i_buv.x, inv_v(raw_uv.y * i_buv.w + i_buv.y), next_uv);
    v_uvo.z = rate;
    v_uvo.w = i_fb.y;
}
@end

@vs model_unlit_vs
@include_block vs_uniforms
@include_block flipbook_vs
@include_block model_in
layout(location=0) out vec4 v_color;
layout(location=1) out vec2 v_uv;
void main() {
    gl_Position = view_proj * model_world(a_pos_u.xyz);
    v_color = i_col * a_col;
    v_uv = model_uv();
}
@end

@vs model_lit_vs
@include_block vs_uniforms
@include_block flipbook_vs
@include_block model_in
layout(location=0) out vec4 v_color;
layout(location=1) out vec2 v_uv;
layout(location=2) out vec3 v_n;
layout(location=3) out vec3 v_b;
layout(location=4) out vec3 v_t;
void main() {
    gl_Position = view_proj * model_world(a_pos_u.xyz);
    v_color = i_col * a_col;
    v_uv = model_uv();
    v_n = model_dir(a_nrm_v.xyz);
    v_b = model_dir(a_bin.xyz);
    v_t = model_dir(a_tan.xyz);
}
@end

@vs model_dist_vs
@include_block vs_uniforms
@include_block flipbook_vs
@include_block model_in
layout(location=0) out vec4 v_color;
layout(location=1) out vec2 v_uv;
layout(location=5) out vec4 v_posp;
layout(location=6) out vec4 v_projt;
layout(location=7) out vec4 v_projb;
void main() {
    vec4 wp = model_world(a_pos_u.xyz);
    gl_Position = view_proj * wp;
    v_color = i_col * a_col;
    v_uv = model_uv();
    v_posp = gl_Position;
    v_projt = view_proj * (wp + vec4(model_dir(a_tan.xyz), 0.0));
    v_projb = view_proj * (wp + vec4(model_dir(a_bin.xyz), 0.0));
}
@end

@vs model_adunlit_vs
@include_block vs_uniforms
@include_block flipbook_vs
@include_block model_in
@include_block model_advanced_in
layout(location=0) out vec4 v_color;
layout(location=2) out vec3 v_n;
void main() {
    gl_Position = view_proj * model_world(a_pos_u.xyz);
    v_color = i_col * a_col;
    v_n = model_dir(a_nrm_v.xyz);
    model_advanced(vec2(a_pos_u.w, a_nrm_v.w), model_uv());
}
@end

@vs model_adlit_vs
@include_block vs_uniforms
@include_block flipbook_vs
@include_block model_in
@include_block model_advanced_in
layout(location=0) out vec4 v_color;
layout(location=2) out vec3 v_n;
layout(location=3) out vec3 v_b;
layout(location=4) out vec3 v_t;
void main() {
    gl_Position = view_proj * model_world(a_pos_u.xyz);
    v_color = i_col * a_col;
    v_n = model_dir(a_nrm_v.xyz);
    v_b = model_dir(a_bin.xyz);
    v_t = model_dir(a_tan.xyz);
    model_advanced(vec2(a_pos_u.w, a_nrm_v.w), model_uv());
}
@end

@vs model_addist_vs
@include_block vs_uniforms
@include_block flipbook_vs
@include_block model_in
@include_block model_advanced_in
layout(location=0) out vec4 v_color;
layout(location=5) out vec4 v_posp;
layout(location=6) out vec4 v_projt;
layout(location=7) out vec4 v_projb;
void main() {
    vec4 wp = model_world(a_pos_u.xyz);
    gl_Position = view_proj * wp;
    v_color = i_col * a_col;
    v_posp = gl_Position;
    v_projt = view_proj * (wp + vec4(model_dir(a_tan.xyz), 0.0));
    v_projb = view_proj * (wp + vec4(model_dir(a_bin.xyz), 0.0));
    model_advanced(vec2(a_pos_u.w, a_nrm_v.w), model_uv());
}
@end

// ---- fragment shaders ----------------------------------------------------------------------------------------------------

@fs unlit_fs
@include_block fs_uniforms
@include_block color_space_fs
layout(binding=0) uniform texture2D color_tex;
layout(binding=0) uniform sampler color_smp;
layout(location=0) in vec4 v_color;
layout(location=1) in vec2 v_uv;
out vec4 frag_color;
void main() {
    vec4 o = from_srgb_tex(texture(sampler2D(color_tex, color_smp), v_uv)) * v_color;
    o.rgb *= emissive.x;
    if (o.a == 0.0) discard;
    frag_color = to_screen(o);
}
@end

@fs lit_fs
@include_block fs_uniforms
@include_block color_space_fs
layout(binding=0) uniform texture2D color_tex;
layout(binding=0) uniform sampler color_smp;
layout(binding=1) uniform texture2D normal_tex;
layout(binding=1) uniform sampler normal_smp;
layout(location=0) in vec4 v_color;
layout(location=1) in vec2 v_uv;
layout(location=2) in vec3 v_n;
layout(location=3) in vec3 v_b;
layout(location=4) in vec3 v_t;
out vec4 frag_color;
void main() {
    vec4 o = from_srgb_tex(texture(sampler2D(color_tex, color_smp), v_uv)) * v_color;
    vec3 tn = (texture(sampler2D(normal_tex, normal_smp), v_uv).xyz - 0.5) * 2.0;
    vec3 n = normalize(tn.x * v_t + tn.y * v_b + tn.z * v_n);
    float diffuse = max(dot(light_dir.xyz, n), 0.0);
    o.rgb = o.rgb * (light_color.rgb * diffuse + light_ambient.rgb);
    o.rgb *= emissive.x;
    if (o.a == 0.0) discard;
    frag_color = to_screen(o);
}
@end

@fs dist_fs
@include_block fs_uniforms
layout(binding=0) uniform texture2D color_tex;
layout(binding=0) uniform sampler color_smp;
layout(binding=1) uniform texture2D back_tex;
layout(binding=1) uniform sampler back_smp;
@include_block distortion_fs
layout(location=0) in vec4 v_color;
layout(location=1) in vec2 v_uv;
layout(location=5) in vec4 v_posp;
layout(location=6) in vec4 v_projt;
layout(location=7) in vec4 v_projb;
out vec4 frag_color;
void main() {
    vec4 o = texture(sampler2D(color_tex, color_smp), v_uv);
    o.a = o.a * v_color.a;
    o.rgb = distorted_background(o, v_color, v_posp, v_projt, v_projb);
    if (o.a == 0.0) discard;
    frag_color = o;
}
@end

@block advanced_tex
layout(binding=2) uniform texture2D alpha_tex;
layout(binding=2) uniform sampler alpha_smp;
layout(binding=3) uniform texture2D uvdist_tex;
layout(binding=3) uniform sampler uvdist_smp;
layout(binding=4) uniform texture2D blend_tex;
layout(binding=4) uniform sampler blend_smp;
layout(binding=5) uniform texture2D blend_alpha_tex;
layout(binding=5) uniform sampler blend_alpha_smp;
layout(binding=6) uniform texture2D blend_uvdist_tex;
layout(binding=6) uniform sampler blend_uvdist_smp;
@end

@fs adunlit_fs
@include_block fs_uniforms
@include_block color_space_fs
@include_block advanced_fs
layout(binding=0) uniform texture2D color_tex;
layout(binding=0) uniform sampler color_smp;
@include_block advanced_tex
layout(location=0) in vec4 v_color;
layout(location=2) in vec3 v_n;
layout(location=8) in vec4 v_uvo;
layout(location=9) in vec4 v_adist;
layout(location=10) in vec4 v_bad;
layout(location=11) in vec4 v_bfb;
out vec4 frag_color;
void main() {
    vec2 off = uv_distortion_offset(from_srgb_tex(texture(sampler2D(uvdist_tex, uvdist_smp), v_adist.zw))) * uvdist_param.x;
    vec4 o = from_srgb_tex(texture(sampler2D(color_tex, color_smp), v_uvo.xy + off)) * v_color;
    if (fb_param.x > 0.0 && fb_param.y == 1.0) {
        vec4 next = from_srgb_tex(texture(sampler2D(color_tex, color_smp), v_bfb.zw + off)) * v_color;
        o = mix(o, next, v_uvo.z);
    }
    vec4 at = from_srgb_tex(texture(sampler2D(alpha_tex, alpha_smp), v_adist.xy + off));
    o.a *= at.r * at.a;
    vec2 boff = uv_distortion_offset(from_srgb_tex(texture(sampler2D(blend_uvdist_tex, blend_uvdist_smp), v_bad.zw))) * uvdist_param.y;
    vec4 bt = from_srgb_tex(texture(sampler2D(blend_tex, blend_smp), v_bfb.xy + boff));
    vec4 bat = from_srgb_tex(texture(sampler2D(blend_alpha_tex, blend_alpha_smp), v_bad.xy + boff));
    bt.a *= bat.r * bat.a;
    apply_texture_blending(o, bt, blend_param.x);
    if (falloff_param.x == 1.0) {
        vec3 to_cam = normalize(-camera_front.xyz);
        float cdn = clamp(dot(to_cam, normalize(v_n)), 0.0, 1.0);
        vec4 fc = mix(falloff_end, falloff_begin, pow(cdn, falloff_param.z));
        if (falloff_param.y == 0.0) o.rgb += fc.rgb;
        else if (falloff_param.y == 1.0) o.rgb -= fc.rgb;
        else if (falloff_param.y == 2.0) o.rgb *= fc.rgb;
        o.a *= fc.a;
    }
    o.rgb *= emissive.x;
    if (o.a <= max(0.0, v_uvo.w)) discard;
    o.rgb = mix(edge_color.rgb * edge_param.y, o.rgb, ceil((o.a - v_uvo.w) - edge_param.x));
    frag_color = to_screen(o);
}
@end

@fs adlit_fs
@include_block fs_uniforms
@include_block color_space_fs
@include_block advanced_fs
layout(binding=0) uniform texture2D color_tex;
layout(binding=0) uniform sampler color_smp;
layout(binding=1) uniform texture2D normal_tex;
layout(binding=1) uniform sampler normal_smp;
@include_block advanced_tex
layout(location=0) in vec4 v_color;
layout(location=2) in vec3 v_n;
layout(location=3) in vec3 v_b;
layout(location=4) in vec3 v_t;
layout(location=8) in vec4 v_uvo;
layout(location=9) in vec4 v_adist;
layout(location=10) in vec4 v_bad;
layout(location=11) in vec4 v_bfb;
out vec4 frag_color;
void main() {
    vec2 off = uv_distortion_offset(from_srgb_tex(texture(sampler2D(uvdist_tex, uvdist_smp), v_adist.zw))) * uvdist_param.x;
    vec4 o = from_srgb_tex(texture(sampler2D(color_tex, color_smp), v_uvo.xy + off)) * v_color;
    vec3 tn = (texture(sampler2D(normal_tex, normal_smp), v_uvo.xy + off).xyz - 0.5) * 2.0;
    vec3 n = normalize(tn.x * v_t + tn.y * v_b + tn.z * v_n);
    if (fb_param.x > 0.0 && fb_param.y == 1.0) {
        vec4 next = from_srgb_tex(texture(sampler2D(color_tex, color_smp), v_bfb.zw + off)) * v_color;
        o = mix(o, next, v_uvo.z);
    }
    vec4 at = from_srgb_tex(texture(sampler2D(alpha_tex, alpha_smp), v_adist.xy + off));
    o.a *= at.r * at.a;
    vec2 boff = uv_distortion_offset(from_srgb_tex(texture(sampler2D(blend_uvdist_tex, blend_uvdist_smp), v_bad.zw))) * uvdist_param.y;
    vec4 bt = from_srgb_tex(texture(sampler2D(blend_tex, blend_smp), v_bfb.xy + boff));
    vec4 bat = from_srgb_tex(texture(sampler2D(blend_alpha_tex, blend_alpha_smp), v_bad.xy + boff));
    bt.a *= bat.r * bat.a;
    apply_texture_blending(o, bt, blend_param.x);
    float diffuse = max(dot(light_dir.xyz, n), 0.0);
    o.rgb = o.rgb * (light_color.rgb * diffuse + light_ambient.rgb);
    if (falloff_param.x == 1.0) {
        vec3 to_cam = normalize(-camera_front.xyz);
        float cdn = clamp(dot(to_cam, n), 0.0, 1.0);
        vec4 fc = mix(falloff_end, falloff_begin, pow(cdn, falloff_param.z));
        if (falloff_param.y == 0.0) o.rgb += fc.rgb;
        else if (falloff_param.y == 1.0) o.rgb -= fc.rgb;
        else if (falloff_param.y == 2.0) o.rgb *= fc.rgb;
        o.a *= fc.a;
    }
    o.rgb *= emissive.x;
    if (o.a <= max(0.0, v_uvo.w)) discard;
    o.rgb = mix(edge_color.rgb * edge_param.y, o.rgb, ceil((o.a - v_uvo.w) - edge_param.x));
    frag_color = to_screen(o);
}
@end

@fs addist_fs
@include_block fs_uniforms
@include_block advanced_fs
layout(binding=0) uniform texture2D color_tex;
layout(binding=0) uniform sampler color_smp;
layout(binding=1) uniform texture2D back_tex;
layout(binding=1) uniform sampler back_smp;
@include_block advanced_tex
@include_block distortion_fs
layout(location=0) in vec4 v_color;
layout(location=5) in vec4 v_posp;
layout(location=6) in vec4 v_projt;
layout(location=7) in vec4 v_projb;
layout(location=8) in vec4 v_uvo;
layout(location=9) in vec4 v_adist;
layout(location=10) in vec4 v_bad;
layout(location=11) in vec4 v_bfb;
out vec4 frag_color;
void main() {
    vec2 off = uv_distortion_offset(texture(sampler2D(uvdist_tex, uvdist_smp), v_adist.zw)) * uvdist_param.x;
    vec4 o = texture(sampler2D(color_tex, color_smp), v_uvo.xy + off);
    o.a = o.a * v_color.a;
    if (fb_param.x > 0.0 && fb_param.y == 1.0) {
        vec4 next = texture(sampler2D(color_tex, color_smp), v_bfb.zw + off) * v_color;
        o = mix(o, next, v_uvo.z);
    }
    vec4 at = texture(sampler2D(alpha_tex, alpha_smp), v_adist.xy + off);
    o.a *= at.r * at.a;
    vec2 boff = uv_distortion_offset(texture(sampler2D(blend_uvdist_tex, blend_uvdist_smp), v_bad.zw)) * uvdist_param.y;
    vec4 bt = texture(sampler2D(blend_tex, blend_smp), v_bfb.xy + boff);
    vec4 bat = texture(sampler2D(blend_alpha_tex, blend_alpha_smp), v_bad.xy + boff);
    bt.a *= bat.r * bat.a;
    apply_texture_blending(o, bt, blend_param.x);
    if (o.a <= max(0.0, v_uvo.w)) discard;
    o.rgb = distorted_background(o, v_color, v_posp, v_projt, v_projb);
    frag_color = o;
}
@end

@program sprite_unlit sprite_unlit_vs unlit_fs
@program sprite_lit sprite_lit_vs lit_fs
@program sprite_dist sprite_dist_vs dist_fs
@program sprite_adunlit sprite_adunlit_vs adunlit_fs
@program sprite_adlit sprite_adlit_vs adlit_fs
@program sprite_addist sprite_addist_vs addist_fs
@program model_unlit model_unlit_vs unlit_fs
@program model_lit model_lit_vs lit_fs
@program model_dist model_dist_vs dist_fs
@program model_adunlit model_adunlit_vs adunlit_fs
@program model_adlit model_adlit_vs adlit_fs
@program model_addist model_addist_vs addist_fs
