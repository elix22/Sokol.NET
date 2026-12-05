// skeleton.glsl - Anim2D skeleton batches (Render/SkeletonRenderer.cs).
// Vertices are already in world space; the game's view-projection matrix places them.
// Textures are premultiplied. Two-colour tint: the texel's brightness picks a colour between the dark and the
// light colour. With the dark colour black this is ordinary tinting. The dark colour's alpha is 1 for normal
// blending and 0 for additive, which zeroes the output alpha so the same blend state adds.

@vs skel_vs

layout(binding=0) uniform skel_params {
    mat4 view_proj;
    vec4 scale;     // x: the pixels' alpha and colour scaled (1; a glowing slot drawn into the glow at its strength)
};

in vec2 pos;
in vec2 uv;
in vec4 light;
in vec4 dark;

out vec2 v_uv;
out vec4 v_light;
out vec4 v_dark;
out vec2 v_world;

void main()
{
    gl_Position = view_proj * vec4(pos, 0.0, 1.0);
    v_world = pos;
    v_uv = uv;
    v_light = vec4(light.rgb, light.a * scale.x);
    v_dark = dark;
}

@end

@fs skel_fs

layout(binding=0) uniform texture2D skel_tex;
layout(binding=0) uniform sampler skel_smp;

// 2D lights (plan M12): a lit slot's pixels take the ambient plus each light by distance (as if it hung height above the
// picture) and, for a spot, by the angle from its direction.
layout(binding=1) uniform skel_lights {
    vec4 ambient;       // rgb: where no light reaches; w: 1 = this draw is lit
    vec4 counts;        // x: how many lights
    vec4 lpos[8];       // x, y; height / radius; 1 / radius
    vec4 lcol[8];       // rgb * intensity; w: 0 fades gently, 1 sooner (the falloff)
    vec4 ldir[8];       // direction x, y; cos of the inner and outer half angles (a point light: -2, -2)
};

in vec2 v_uv;
in vec4 v_light;
in vec4 v_dark;
in vec2 v_world;
out vec4 frag_color;

// Distances in radii of the light (they stay small: half floats overflow past 65504, a squared world distance would)
vec3 one_light(vec4 p, vec4 c, vec4 dir)
{
    vec2 d = (v_world - p.xy) * p.w;
    float d2 = dot(d, d);
    float t = clamp(1.0 - d2, 0.0, 1.0);
    float fade = mix(t, t * t, c.w);
    float facing = p.z * inversesqrt(d2 + p.z * p.z + 1e-6);              // light on a flat picture from above
    float cone = 1.0;
    if (dir.w > -1.5)
        cone = smoothstep(dir.w, max(dir.z, dir.w + 1e-3), dot(d, dir.xy) * inversesqrt(d2 + 1e-6));
    return c.rgb * (fade * facing * cone);
}

// Each light by a constant index, no loop: the Adreno 308's GLES 3.0 compiler (Huawei AGS-L09, Android 8) ends the
// whole process when the uniform arrays are indexed by a loop counter
vec3 lighting()
{
    vec3 sum = ambient.rgb;
    float n = counts.x;
    if (n > 0.5) sum += one_light(lpos[0], lcol[0], ldir[0]);
    if (n > 1.5) sum += one_light(lpos[1], lcol[1], ldir[1]);
    if (n > 2.5) sum += one_light(lpos[2], lcol[2], ldir[2]);
    if (n > 3.5) sum += one_light(lpos[3], lcol[3], ldir[3]);
    if (n > 4.5) sum += one_light(lpos[4], lcol[4], ldir[4]);
    if (n > 5.5) sum += one_light(lpos[5], lcol[5], ldir[5]);
    if (n > 6.5) sum += one_light(lpos[6], lcol[6], ldir[6]);
    if (n > 7.5) sum += one_light(lpos[7], lcol[7], ldir[7]);
    return sum;
}

void main()
{
    vec2 uv = v_uv;
    vec4 dk = v_dark;
    // Text from the distance-field glyph atlas (dark alpha 204/255, Core/Text/GlyphAtlas.cs): the texel is the distance
    // from the letter's edge (0.5 on it); a smooth step a pixel wide makes the edge at any scale.
    if (abs(v_dark.a - 0.8) < 0.03) {
        float d = texture(sampler2D(skel_tex, skel_smp), uv).a;
        float w = max(fwidth(d) * 0.7, 0.004);
        float c = smoothstep(0.5 - w, 0.5 + w, d);
        frag_color = vec4(v_light.rgb * v_light.a * c, v_light.a * c);
        return;
    }
    // A vector shape's radial gradient (dark alpha 0.5; images use 0 or 1): the texture coordinate is the point's place in
    // the gradient's own space, so its length is the gradient position, exact per pixel. The dark red channel holds the
    // gradient's row of the ramp texture (256 x 64, Core/Vector/VectorMesh.cs GradientRamps).
    if (abs(v_dark.a - 0.5) < 0.25) {
        float t = clamp(length(v_uv), 0.0, 1.0);
        float row = floor(v_dark.r * 255.0 + 0.5);
        uv = vec2((0.5 + t * 255.0) / 256.0, (row + 0.5) / 64.0);
        dk = vec4(0.0, 0.0, 0.0, 1.0);
    }
    vec4 p = texture(sampler2D(skel_tex, skel_smp), uv);
    vec3 rgb = (dk.rgb * p.a + p.rgb * (v_light.rgb - dk.rgb)) * v_light.a;
    if (ambient.w > 0.5) rgb *= lighting();
    frag_color = vec4(rgb, p.a * v_light.a * dk.a);
}

@end

@program skel skel_vs skel_fs

// ── Layer blending (the blend modes a fixed blend state cannot do) ──────────────────────────────────────────────────
// A slot with such a mode is drawn alone into a layer; this pass combines the layer (source) with a copy of what was
// drawn before it (backdrop), pixel for pixel, into a new canvas. Both are premultiplied. The formulas are the W3C
// Compositing and Blending Level 1 ones: separable modes per channel, hue / saturation / colour / luminosity on the
// whole colour. The result is the source over the backdrop with the blended colour where both cover.

@vs comp_vs

layout(binding=0) uniform comp_vs_params {
    vec4 flip;      // x: 1 when the render target's first row is its top (Metal, D3D)
    vec4 place;     // the quad's place: clip = canvas clip * place.xy + place.zw (a smaller target than the canvas)
    vec4 rect;      // the textures read: uv = (canvas uv - rect.xy) * rect.zw (smaller ones covering part of the canvas)
};

in vec2 cpos;
out vec2 c_uv;

void main()
{
    gl_Position = vec4(cpos * place.xy + place.zw, 0.0, 1.0);
    vec2 uv = cpos * 0.5 + 0.5;
    if (flip.x > 0.5) uv.y = 1.0 - uv.y;
    c_uv = (uv - rect.xy) * rect.zw;
}

@end

@fs comp_fs

layout(binding=1) uniform comp_fs_params {
    vec4 mode;      // x: the blend mode (SlotBlend - 4: overlay 0 ... luminosity 12); y: 1 = just copy the source,
                    // 2 = the source blurred (13 taps, zw a step) times x (a glow, added)
};

layout(binding=0) uniform texture2D comp_src;
layout(binding=1) uniform texture2D comp_dst;
layout(binding=0) uniform sampler comp_smp;

in vec2 c_uv;
out vec4 frag_color;

float lum(vec3 c) { return dot(c, vec3(0.3, 0.59, 0.11)); }

vec3 clip_color(vec3 c)
{
    float l = lum(c);
    float n = min(min(c.r, c.g), c.b);
    float x = max(max(c.r, c.g), c.b);
    if (n < 0.0) c = l + (c - l) * l / max(l - n, 1e-5);
    if (x > 1.0) c = l + (c - l) * (1.0 - l) / max(x - l, 1e-5);
    return c;
}

vec3 set_lum(vec3 c, float l) { return clip_color(c + (l - lum(c))); }

float sat(vec3 c) { return max(max(c.r, c.g), c.b) - min(min(c.r, c.g), c.b); }

vec3 set_sat(vec3 c, float s)
{
    float mx = max(max(c.r, c.g), c.b);
    float mn = min(min(c.r, c.g), c.b);
    float range = mx - mn;
    if (range <= 1e-5) return vec3(0.0);
    return (c - mn) * s / range;
}

float soft_d(float b) { return b <= 0.25 ? ((16.0 * b - 12.0) * b + 4.0) * b : sqrt(b); }

float hard(float b, float s) { return s <= 0.5 ? b * 2.0 * s : b + (2.0 * s - 1.0) - b * (2.0 * s - 1.0); }

float sep(int m, float b, float s)
{
    if (m == 0) return hard(s, b);                                  // overlay = hard light with the two swapped
    if (m == 1) return min(b, s);                                   // darken
    if (m == 2) return max(b, s);                                   // lighten
    if (m == 3) return b <= 0.0 ? 0.0 : (s >= 1.0 ? 1.0 : min(1.0, b / (1.0 - s)));          // colour dodge
    if (m == 4) return b >= 1.0 ? 1.0 : (s <= 0.0 ? 0.0 : 1.0 - min(1.0, (1.0 - b) / s));   // colour burn
    if (m == 5) return hard(b, s);                                  // hard light
    if (m == 6) return s <= 0.5 ? b - (1.0 - 2.0 * s) * b * (1.0 - b) : b + (2.0 * s - 1.0) * (soft_d(b) - b);   // soft light
    if (m == 7) return abs(b - s);                                  // difference
    return b + s - 2.0 * b * s;                                     // exclusion
}

void main()
{
    if (mode.y > 1.5 && mode.y < 2.5)
    {
        // a glow: the source blurred in one go (13 taps: the middle and two rings of six, zw a step) times x
        vec2 st = mode.zw;
        vec4 b = texture(sampler2D(comp_src, comp_smp), c_uv) * 0.2;
        vec4 r1 = texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(1.5, 0.0))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(-1.5, 0.0))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(0.75, 1.3))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(-0.75, 1.3))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(0.75, -1.3))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(-0.75, -1.3));
        vec4 r2 = texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(0.0, 3.2))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(0.0, -3.2))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(2.77, 1.6))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(-2.77, 1.6))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(2.77, -1.6))
                + texture(sampler2D(comp_src, comp_smp), c_uv + st * vec2(-2.77, -1.6));
        frag_color = (b + r1 * 0.08 + r2 * 0.0533) * mode.x;
        return;
    }
    vec4 s = texture(sampler2D(comp_src, comp_smp), c_uv);
    if (mode.y > 2.5) { frag_color = s * mode.x; return; }
    if (mode.y > 0.5) { frag_color = s; return; }
    vec4 d = texture(sampler2D(comp_dst, comp_smp), c_uv);
    vec3 cs = s.a > 1e-5 ? s.rgb / s.a : vec3(0.0);
    vec3 cb = d.a > 1e-5 ? d.rgb / d.a : vec3(0.0);
    int m = int(mode.x + 0.5);
    vec3 bl;
    if (m <= 8) bl = vec3(sep(m, cb.r, cs.r), sep(m, cb.g, cs.g), sep(m, cb.b, cs.b));
    else if (m == 9) bl = set_lum(set_sat(cs, sat(cb)), lum(cb));     // hue
    else if (m == 10) bl = set_lum(set_sat(cb, sat(cs)), lum(cb));    // saturation
    else if (m == 11) bl = set_lum(cs, lum(cb));                      // colour
    else bl = set_lum(cb, lum(cs));                                   // luminosity
    vec3 rgb = s.rgb * (1.0 - d.a) + d.rgb * (1.0 - s.a) + s.a * d.a * clamp(bl, 0.0, 1.0);
    frag_color = vec4(rgb, s.a + d.a * (1.0 - s.a));
}

@end

@program comp comp_vs comp_fs
