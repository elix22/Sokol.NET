#!/usr/bin/env python3
# Generates shaders/web/<name>_web.glsl (WebGL2 / glsl300es) from the storage-buffer shaders.
# Only the instance fetch changes: the readonly storage buffer becomes per-instance vertex attributes
# (the C# side binds the instance buffer with SG_VERTEXSTEP_PER_INSTANCE and a per-draw byte offset
# instead of inst_base). GL depth range fix: gl_FragDepth and shadow compares map clip z [0,1] to the
# GL window depth z*0.5+0.5 (WebGL2 has no glClipControl).
import re, sys, os

# usage: python3 shaders/web/make_web_shaders.py shaders   (from examples/box3dPhysics)
ROOT = sys.argv[1]  # examples/box3dPhysics/shaders
SHADERS = [
    "shapes/cube", "shapes/sphere", "shapes/capsule", "shapes/geom", "shapes/edge",
    "shapes/shadow_caster_cube", "shapes/shadow_caster_sphere", "shapes/shadow_caster_capsule", "shapes/shadow_caster_geom",
    "post/depth_only_cube", "post/depth_only_sphere", "post/depth_only_capsule", "post/depth_only_geom",
    "post/mask_sphere", "post/mask_capsule", "post/mask_hull",
    "overlays/line", "overlays/point", "overlays/world_text",
]

HEADER = """// GENERATED for the WebGL2 (glsl300es) build from {src} by make_web_shaders.py - edit the original, then regenerate.
// WebGL2 has no storage buffers: the per-instance struct arrives as per-instance vertex attributes
// (SG_VERTEXSTEP_PER_INSTANCE). The draw's first instance is a vertex-buffer byte offset set by the
// renderer, so inst_base is not added here (it stays referenced so the ub_draw block and its C# struct
// keep their layout). WebGL2 also has no glClipControl: depth writes and shadow compares map the
// [0,1] clip depth to GL's window depth (z * 0.5 + 0.5).
"""


def vs_section(text):
    m = re.search(r"#pragma sokol @vs \w+\n(.*?)#pragma sokol @end", text, re.S)
    return m.start(1), m.end(1)


def convert(name):
    src_path = os.path.join(ROOT, name + ".glsl")
    text = open(src_path).read()
    base = os.path.basename(name)

    vs0, vs1 = vs_section(text)
    vs = text[vs0:vs1]

    # every readonly buffer in the VS
    buffers = list(re.finditer(r"layout\s*\(\s*binding\s*=\s*(\d+)\s*\)\s*readonly buffer\s+(\w+)\s*\{\s*(\w+)\s+(\w+)\s*\[\s*\]\s*;\s*\}\s*;\n?", vs))
    assert buffers, name
    instance_buf = None
    edge_buf = None
    for b in buffers:
        if b.group(2) == "edge_endpoints":
            edge_buf = b
        else:
            assert instance_buf is None, name
            instance_buf = b
    struct_name, array_name = instance_buf.group(3), instance_buf.group(4)

    sm = re.search(r"struct\s+" + struct_name + r"\s*\{(.*?)\};", vs, re.S)
    fields = re.findall(r"^\s*(u?i?vec4)\s+(\w+)\s*;", sm.group(1), re.M)
    assert fields, name

    attr_decl = "// per-instance attributes (one vertex-buffer slot, step per instance), in " + struct_name + " field order\n"
    attr_decl += "".join(f"in {t} inst_{f};\n" for t, f in fields)
    ctor = struct_name + "( " + ", ".join("inst_" + f for _, f in fields) + " )"

    # drop the buffer declarations
    new_vs = vs
    for b in sorted(buffers, key=lambda b: -b.start()):
        repl = ""
        if b is edge_buf:
            # immutable per-geometry endpoints: an RGBA32F data texture read with texelFetch
            repl = ("// edge endpoints: RGBA32F data texture (2 texels per edge, row-major), texelFetch only.\n"
                    "#pragma sokol @image_sample_type edge_endpoints unfilterable_float\n"
                    "layout( binding = 1 ) uniform texture2D edge_endpoints;\n"
                    "#pragma sokol @sampler_type smp_endpoints nonfiltering\n"
                    "layout( binding = 0 ) uniform sampler smp_endpoints;\n\n"
                    "vec4 fetch_endpoint( int i )\n"
                    "{\n"
                    "\tint w = textureSize( sampler2D( edge_endpoints, smp_endpoints ), 0 ).x;\n"
                    "\treturn texelFetch( sampler2D( edge_endpoints, smp_endpoints ), ivec2( i % w, i / w ), 0 );\n"
                    "}\n")
        new_vs = new_vs[:b.start()] + repl + new_vs[b.end():]

    # instance attributes go after the last per-vertex input (or where the buffer was when there is none)
    ins = list(re.finditer(r"^in\s+\w+\s+\w+\s*;[^\n]*\n", new_vs, re.M))
    if ins:
        pos = ins[-1].end()
        new_vs = new_vs[:pos] + "\n" + attr_decl + new_vs[pos:]
    else:
        sm2 = re.search(r"struct\s+" + struct_name + r"\s*\{.*?\};\n", new_vs, re.S)
        pos = sm2.end()
        new_vs = new_vs[:pos] + "\n" + attr_decl + new_vs[pos:]

    # instance fetch
    fetch_re = re.compile(re.escape(array_name) + r"\s*\[\s*(inst_base\.x\s*\+\s*)?gl_InstanceIndex\s*\]")
    assert fetch_re.search(new_vs), name
    new_vs = fetch_re.sub(ctor, new_vs)

    if edge_buf is not None:
        e_re = re.compile(r"ee_items\s*\[([^\]]+)\]\.pos_and_flag")
        assert e_re.search(new_vs), name
        new_vs = e_re.sub(lambda m: "fetch_endpoint( " + m.group(1).strip() + " )", new_vs)

    # keep ub_draw alive when inst_base was its only use (no math change: + 0.0)
    code = re.sub(r"//[^\n]*", "", new_vs)
    if re.search(r"uniform ub_draw", code) and len(re.findall(r"\binst_base\b", code)) == 1:
        idx = new_vs.rstrip().rfind("}")
        new_vs = (new_vs[:idx] + "\t// keeps ub_draw (inst_base) in the reflection: never taken, inst_base.x is a first-instance index\n"
                  "\tif ( inst_base.x < 0 )\n\t{\n\t\tgl_Position = vec4( 0.0 );\n\t}\n" + new_vs[idx:])

    text = text[:vs0] + new_vs + text[vs1:]

    # GL window depth for impostor depth writes
    text, n1 = re.subn(r"gl_FragDepth = hit_clip\.z / hit_clip\.w;",
                       "gl_FragDepth = ( hit_clip.z / hit_clip.w ) * 0.5 + 0.5; // GL window depth", text)
    text, n2 = re.subn(r"gl_FragDepth = dot\( depth_row, vec4\( (.*?) \) \);",
                       r"gl_FragDepth = dot( depth_row, vec4( \1 ) ) * 0.5 + 0.5; // GL window depth", text)
    # conservative depth layout is not in GLSL ES 3.00
    text = re.sub(r"layout\( depth_greater \) out float gl_FragDepth;\n", "", text)
    # shadow compare against GL window depth
    text, n3 = re.subn(r"sampleShadowPCF\( tex_shadow, smp_shadow, cascade, light_uv, depth_bias,",
                       "sampleShadowPCF( tex_shadow, smp_shadow, cascade, vec3( light_uv.xy, light_uv.z * 0.5 + 0.5 ), depth_bias * 0.5,",
                       text)

    # GLSL ES 3.00 has no `sample` qualifier (needs OES_shader_multisample_interpolation). These passes are
    # single-sample, where `sample` changes nothing.
    text = re.sub(r"^sample (out|in) ", r"\1 ", text, flags=re.M)
    # GLSL ES 3.00 has no noperspective: interpolate (d * w) and w perspective-correct, d = ratio per fragment
    # (exactly the screen-linear value noperspective gives).
    if "noperspective out float v_dist_from_axis_px;" in text:
        text, a = re.subn(r"noperspective out float v_dist_from_axis_px;[^\n]*\n",
                          "out float v_dist_from_axis_px_w; // d * clip w (no noperspective in GLSL ES 3.00)\n"
                          "out float v_clip_w;\n", text)
        text, b = re.subn(r"(\n\s*)v_dist_from_axis_px = (side \* quad_half_px);",
                          r"\1v_dist_from_axis_px_w = ( \2 ) * clip_pos.w;\1v_clip_w = clip_pos.w;", text)
        text, c = re.subn(r"noperspective in float v_dist_from_axis_px;[^\n]*\n",
                          "in float v_dist_from_axis_px_w;\nin float v_clip_w;\nfloat v_dist_from_axis_px; // screen-linear, set first thing in main\n",
                          text)
        fs0 = text.index("#pragma sokol @fs")
        m = re.compile(r"void main\(\s*\)\s*\{\n").search(text, fs0)
        text = text[:m.end()] + "\tv_dist_from_axis_px = v_dist_from_axis_px_w / v_clip_w;\n" + text[m.end():]
        assert a == 1 and b == 1 and c == 1, (name, a, b, c)

    # The overlays read the R32F linear depth with textureLod at level 0 (one texel per pixel). R32F is not
    # filterable on WebGL2 without OES_texture_float_linear (Mali / many phones): unfilterable + a
    # nonfiltering sampler on the web.
    text = text.replace("#pragma sokol @image_sample_type tex_depth float", "#pragma sokol @image_sample_type tex_depth unfilterable_float")
    text = text.replace("#pragma sokol @sampler_type smp_depth filtering", "#pragma sokol @sampler_type smp_depth nonfiltering")

    text = HEADER.format(src=name + ".glsl") + "\n" + text
    out_dir = os.path.join(ROOT, "web")
    os.makedirs(out_dir, exist_ok=True)
    out = os.path.join(out_dir, base + "_web.glsl")
    open(out, "w").write(text)
    print(f"{out}: {len(fields)} instance attrs, depth writes {n1 + n2}, shadow compares {n3}")


for s in SHADERS:
    convert(s)
