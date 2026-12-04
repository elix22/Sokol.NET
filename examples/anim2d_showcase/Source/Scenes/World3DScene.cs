using System;
using System.Collections.Generic;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;
using static Sokol.SApp;
using static Sokol.SG;
using static world3d_shader_cs.Shaders;

/// <summary>
/// Scene 12: Anim2D in a Sokol.NET 3D scene. A tiled ground and boxes drawn with the scene's own 3D shader and depth;
/// the characters stand in it, upright and facing the orbiting camera (Placement.Standing), sorted far to near and
/// depth-tested, so the boxes hide them; the vector landscape hangs on a wall (Placement.OnPlane), its detail following
/// the distance; a 2D overlay is drawn flat on top. The status shows the frame time, measured here.
/// </summary>
sealed unsafe class World3DScene : IShowcaseScene
{
    struct Vertex { public Vector3 Pos, Normal; public uint Color; }

    static readonly string[] Rigs = { "hero", "kit", "noodle", "pip", "hud" };
    readonly Dictionary<string, SkeletonData> _data = new();
    SkeletonData? _vector;
    string? _error;
    sg_buffer _vbuf, _ibuf;
    sg_pipeline _pip;
    int _indexCount;
    bool _made;
    SkeletonRenderer? _inWorld;
    float _time, _swing, _distance = 9;
    bool _orbiting = true;
    double _avgMs, _last;
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    // the characters: where they stand (the walker's place is worked out each frame)
    readonly List<(SkeletonInstance s, Vector3 at, float scale, bool walker)> _cast = new();
    SkeletonInstance? _sign, _hud;
    Vector4 _hudBox;          // the overlay's box at scale 1, to fit it in the corner
    readonly List<(float dist, int index)> _order = new();
    // one comparer, made once (a lambda handed to Sort is wrapped anew each call)
    static readonly Comparer<(float dist, int index)> FarFirst = Comparer<(float dist, int index)>.Create((a, b) => a.dist.CompareTo(b.dist));
    Vector3 _walkerWas;

    // boxes: centre, size, colour
    static readonly (Vector3 c, Vector3 s, uint col)[] Boxes =
    {
        (new(-3.0f, 0.75f, -1.0f), new(1.5f, 1.5f, 1.5f), Rgb(0.80f, 0.42f, 0.30f)),
        (new(2.6f, 1.0f, 1.4f), new(1.2f, 2.0f, 1.2f), Rgb(0.35f, 0.55f, 0.85f)),
        (new(0.5f, 0.5f, 3.6f), new(1.0f, 1.0f, 1.0f), Rgb(0.90f, 0.75f, 0.30f)),
        (new(-1.2f, 0.4f, 2.4f), new(0.8f, 0.8f, 0.8f), Rgb(0.55f, 0.75f, 0.45f)),
        (new(0.0f, 2.0f, -5.0f), new(9.0f, 4.0f, 0.4f), Rgb(0.82f, 0.80f, 0.76f)),        // the wall the sign hangs on
    };

    public bool Ready => _data.Count == Rigs.Length && _vector != null;
    public string Status => _error ?? (Ready
        ? $"{_cast.Count} characters in a 3D scene · {(_orbiting ? "camera orbiting" : "camera still")} · frame {_avgMs:0.0} ms ({1000 / Math.Max(_avgMs, 0.1):0} fps)"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Orbit", () => _orbiting = !_orbiting),
        ("Closer", () => _distance = MathF.Max(5, _distance / 1.25f)),
        ("Farther", () => _distance = MathF.Min(30, _distance * 1.25f)),
        ("+6 crowd", () => AddCrowd(6)),
    };

    public void Load()
    {
        foreach (var name in Rigs)
        {
            byte[]? pages = null, png = null, rig = null;
            string n = name;
            void Try()
            {
                if (pages == null || png == null || rig == null) return;
                try
                {
                    var tp = TexturePages.Read(pages);
                    PageTextures.Load(tp.Pages[0], png);
                    _data[n] = RigBinary.Read(rig, tp);
                    Finish();
                }
                catch (Exception e) { _error = $"Could not read {n}: {e.Message}"; }
            }
            Fetch($"anim2d/{n}.pages.json", b => { pages = b; Try(); });
            Fetch($"anim2d/{n}.png", b => { png = b; Try(); });
            Fetch($"anim2d/{n}.rigb", b => { rig = b; Try(); });
        }
        Fetch("anim2d/vector.rigb", b =>
        {
            try { _vector = RigBinary.Read(b); Finish(); }
            catch (Exception e) { _error = "Could not read the vector landscape: " + e.Message; }
        });
    }

    void Fetch(string path, Action<byte[]> done) =>
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status == SFileLoadStatus.Success && bytes != null) done(bytes);
            else _error = $"Could not load {p} ({status})";
        });

    SkeletonInstance Make(string rig, string anim, string? skin = null)
    {
        var d = _data[rig];
        var s = new SkeletonInstance(d);
        if (skin != null) { s.SetSkin(skin); s.SetSlotsToSetupPose(); }
        if (anim.Length > 0) s.Tracks.Play(0, d, anim, true);
        return s;
    }

    void Finish()
    {
        if (!Ready || _cast.Count > 0) return;
        _data["pip"].Nested["hero"] = _data["hero"];
        _cast.Add((Make("hero", "walk", "blue"), Vector3.Zero, 0.0036f, true));                // walks round the middle
        _cast.Add((Make("kit", "wave"), new Vector3(-1.6f, 0, 0.9f), 0.0022f, false));
        _cast.Add((Make("pip", "hop"), new Vector3(1.6f, 0, -0.4f), 0.0022f, false));
        _cast.Add((Make("noodle", "slither"), new Vector3(-0.2f, 0, -2.8f), 0.0026f, false));
        _sign = new SkeletonInstance(_vector!);
        _sign.Tracks.Play(0, _vector!, "spin", true);
        _hud = new SkeletonInstance(_data["hud"]);
        _hud.UpdateWorldTransform();
        _hud.GetBounds(out var hx0, out var hy0, out var hx1, out var hy1);
        _hudBox = new Vector4(hx0, hy0, hx1, hy1);
    }

    void AddCrowd(int n)
    {
        if (!Ready) return;
        var rnd = new Random(_cast.Count * 7919);
        for (int i = 0; i < n; i++)
        {
            float a = (float)(rnd.NextDouble() * MathF.Tau), r = 4.5f + (float)rnd.NextDouble() * 2.5f;
            var at = new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r);
            var s = (i % 3) switch
            {
                0 => Make("kit", i % 2 == 0 ? "idle" : "wave"),
                1 => Make("hero", "walk", "orange"),
                _ => Make("pip", "hop"),
            };
            if (s.Tracks.GetCurrent(0) is { } e) e.TrackTime = (float)rnd.NextDouble();
            _cast.Add((s, at, i % 3 == 1 ? 0.0036f : 0.0022f, false));
        }
    }

    static uint Rgb(float r, float g, float b) => (uint)(r * 255) | (uint)(g * 255) << 8 | (uint)(b * 255) << 16 | 0xFF000000u;

    /// <summary>The ground's tiles and the boxes in one buffer, drawn in one call.</summary>
    void MakeWorld()
    {
        var v = new List<Vertex>(); var ix = new List<ushort>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, uint col)
        {
            int o = v.Count;
            v.Add(new Vertex { Pos = a, Normal = n, Color = col }); v.Add(new Vertex { Pos = b, Normal = n, Color = col });
            v.Add(new Vertex { Pos = c, Normal = n, Color = col }); v.Add(new Vertex { Pos = d, Normal = n, Color = col });
            ix.Add((ushort)o); ix.Add((ushort)(o + 1)); ix.Add((ushort)(o + 2)); ix.Add((ushort)(o + 2)); ix.Add((ushort)(o + 3)); ix.Add((ushort)o);
        }
        // the ground: 16 x 16 tiles of two greens
        for (int z = -8; z < 8; z++)
            for (int x = -8; x < 8; x++)
            {
                uint col = ((x + z) & 1) == 0 ? Rgb(0.42f, 0.66f, 0.38f) : Rgb(0.36f, 0.58f, 0.33f);
                Quad(new(x, 0, z + 1), new(x + 1, 0, z + 1), new(x + 1, 0, z), new(x, 0, z), Vector3.UnitY, col);
            }
        // the sky: a box round everything, inside out, in the fog's colour going lighter up high
        {
            float r = 38;
            uint low = Rgb(0.66f, 0.78f, 0.90f), high = Rgb(0.40f, 0.60f, 0.88f);
            void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int o = v.Count;
                foreach (var p in new[] { a, b, c, d }) v.Add(new Vertex { Pos = p, Normal = Vector3.UnitY, Color = p.Y > 0 ? high : low });
                ix.Add((ushort)o); ix.Add((ushort)(o + 1)); ix.Add((ushort)(o + 2)); ix.Add((ushort)(o + 2)); ix.Add((ushort)(o + 3)); ix.Add((ushort)o);
            }
            Side(new(-r, -2, -r), new(r, -2, -r), new(r, r, -r), new(-r, r, -r));
            Side(new(r, -2, r), new(-r, -2, r), new(-r, r, r), new(r, r, r));
            Side(new(-r, -2, r), new(-r, -2, -r), new(-r, r, -r), new(-r, r, r));
            Side(new(r, -2, -r), new(r, -2, r), new(r, r, r), new(r, r, -r));
            Side(new(-r, r, -r), new(r, r, -r), new(r, r, r), new(-r, r, r));
        }
        // the land round the tiles, out to the sky
        Quad(new(-38, -0.01f, 38), new(38, -0.01f, 38), new(38, -0.01f, -38), new(-38, -0.01f, -38), Vector3.UnitY, Rgb(0.34f, 0.55f, 0.32f));
        foreach (var (c, s, col) in Boxes)
        {
            var h = s / 2;
            Vector3 P(float x, float y, float z) => c + new Vector3(x * h.X, y * h.Y, z * h.Z);
            Quad(P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), Vector3.UnitY, col);       // top
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), Vector3.UnitZ, col);       // front
            Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), -Vector3.UnitZ, col);  // back
            Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), Vector3.UnitX, col);       // right
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), -Vector3.UnitX, col);  // left
        }
        var va = v.ToArray(); var ia = ix.ToArray();
        fixed (Vertex* pv = va)
            _vbuf = sg_make_buffer(new sg_buffer_desc { usage = { vertex_buffer = true, immutable = true }, data = new sg_range { ptr = pv, size = (nuint)(va.Length * sizeof(Vertex)) }, label = "world3d-vertices" });
        fixed (ushort* pi = ia)
            _ibuf = sg_make_buffer(new sg_buffer_desc { usage = { index_buffer = true, immutable = true }, data = new sg_range { ptr = pi, size = (nuint)(ia.Length * 2) }, label = "world3d-indices" });
        _indexCount = ia.Length;
        var desc = new sg_pipeline_desc
        {
            shader = sg_make_shader(world_shader_desc(sg_query_backend())),
            index_type = sg_index_type.SG_INDEXTYPE_UINT16,
            cull_mode = sg_cull_mode.SG_CULLMODE_NONE,
            label = "world3d",
        };
        desc.layout.attrs[ATTR_world_pos].format = sg_vertex_format.SG_VERTEXFORMAT_FLOAT3;
        desc.layout.attrs[ATTR_world_normal].format = sg_vertex_format.SG_VERTEXFORMAT_FLOAT3;
        desc.layout.attrs[ATTR_world_color0].format = sg_vertex_format.SG_VERTEXFORMAT_UBYTE4N;
        desc.depth.compare = sg_compare_func.SG_COMPAREFUNC_LESS_EQUAL;
        desc.depth.write_enabled = true;
        _pip = sg_make_pipeline(desc);
        _made = true;
    }

    public void Update(float dt)
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        if (_last > 0) _avgMs = _avgMs == 0 ? now - _last : _avgMs * 0.95 + (now - _last) * 0.05;
        _last = now;
        _time += dt;
        if (_orbiting) _swing += dt * 0.3f;
        var s224 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_cast);
        for (int i224 = 0; i224 < s224.Length; i224++) { var (s, _, _, _) = s224[i224]; s.Animate(dt); }
        _sign?.Animate(dt);
        _hud?.Animate(dt);
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (!Ready) return;
        if (!_made) MakeWorld();
        // the scene's area as a viewport (the app's views are in logical pixels, bottom-left origin)
        float dpi = sapp_widthf() / MathF.Max(w, 1);
        float vx = x * dpi, vy = sapp_heightf() - (y + h) * dpi, vw = w * dpi, vh = h * dpi;
        sg_apply_viewportf(vx, vy, vw, vh, true);

        // the camera swings to and fro round the front (the wall stands at the back: behind it nothing would show)
        float orbit = MathF.PI / 2 + MathF.Sin(_swing) * 1.15f;
        var eye = new Vector3(MathF.Cos(orbit) * _distance, 2.2f + _distance * 0.22f, MathF.Sin(orbit) * _distance);
        var view = Matrix4x4.CreateLookAt(eye, new Vector3(0, 0.9f, 0), Vector3.UnitY);
        // about 80 degrees across, whatever the area's shape (a wide, short phone area keeps the scene as large)
        float aspect = vw / MathF.Max(vh, 1);
        float fovY = Math.Clamp(2 * MathF.Atan(MathF.Tan(80f * MathF.PI / 360f) / aspect), 30f * MathF.PI / 180f, 58f * MathF.PI / 180f);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(fovY, aspect, 0.2f, 80f);
        var vp = view * proj;

        // 1. the 3D world (depth written)
        sg_apply_pipeline(_pip);
        var bind = new sg_bindings();
        bind.vertex_buffers[0] = _vbuf;
        bind.index_buffer = _ibuf;
        sg_apply_bindings(bind);
        var u = new world_params_t { view_proj = vp, model = Matrix4x4.Identity, eye = new Vector4(eye, 1) };
        sg_apply_uniforms(UB_world_params, new sg_range { ptr = &u, size = (nuint)sizeof(world_params_t) });
        sg_draw(0, (uint)_indexCount, 1);

        // 2. the characters in it: depth-tested against the world, drawn far to near (their edges blend over what is behind)
        _inWorld ??= new SkeletonRenderer(PassFormat.Swapchain()) { DepthTest = true };
        float walkA = _time * 0.5f;
        var walker = new Vector3(MathF.Cos(walkA) * 3.2f, 0, MathF.Sin(walkA) * 3.2f);
        _order.Clear();
        for (int i = 0; i < _cast.Count; i++)
        {
            var at = _cast[i].walker ? walker : _cast[i].at;
            _order.Add((-Vector3.DistanceSquared(at, eye), i));
        }
        _order.Sort(FarFirst);
        var s267 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_order);
        for (int i267 = 0; i267 < s267.Length; i267++)
        {
            var (_, i) = s267[i267];
            var (s, at, scale, isWalker) = _cast[i];
            if (isWalker) at = walker;
            var model = Placement.Standing(at, scale, view);
            if (isWalker)
            {
                // facing the way it walks: mirrored when it walks to the camera's left
                var right = Vector3.TransformNormal(Vector3.UnitX, model);
                if (Vector3.Dot(walker - _walkerWas, right) < 0) model = Matrix4x4.CreateScale(-1, 1, 1) * model;
            }
            s.UpdateWorldTransform();
            _inWorld.Begin(model * vp, vw, vh);
            _inWorld.Draw(s);
            _inWorld.End();
        }
        _walkerWas = walker;
        // the sign on the wall (its front at z = -4.8), 640 x 360 units across 4.8 x 2.7 world units
        if (_sign != null)
        {
            _sign.UpdateWorldTransform();
            var onWall = Placement.OnPlane(new Vector3(0, 0.55f, -4.79f), Vector3.UnitX, Vector3.UnitY, 4.8f / 640f);
            _inWorld.Begin(onWall * vp, vw, vh);
            _inWorld.Draw(_sign);
            _inWorld.End();
        }
        sg_apply_viewportf(0, 0, sapp_widthf(), sapp_heightf(), true);

        // 3. a 2D overlay, flat on top (the app's own view, no depth)
        if (_hud != null)
        {
            // in the top right corner, a fifth of the area's width at most
            float bw = MathF.Max(_hudBox.Z - _hudBox.X, 1), bh = MathF.Max(_hudBox.W - _hudBox.Y, 1);
            float k = MathF.Min(0.6f, MathF.Min(w * 0.2f / bw, h * 0.25f / bh));
            _hud.ScaleX = _hud.ScaleY = k;
            _hud.X = x + w - 10 - _hudBox.Z * k; _hud.Y = y + h - 10 - _hudBox.W * k;
            _hud.UpdateWorldTransform();
            renderer.Begin(viewProj);
            renderer.Draw(_hud);
            renderer.End();
        }
    }
}
