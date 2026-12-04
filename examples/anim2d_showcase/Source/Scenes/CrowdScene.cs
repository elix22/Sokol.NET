using System;
using System.Collections.Generic;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 10: a stress test - many characters and vector props in one scene, as a real game has. Each "+10" adds two
/// walking robots, two cats, two mesh snakes, two bunnies with physics (each carrying a nested robot) and two vector
/// landscapes (gradients, strokes, a turning windmill). They fill a grid that shrinks to fit, so props are drawn at many
/// sizes. The status shows the frame time, measured here.
/// </summary>
sealed class CrowdScene : IShowcaseScene
{
    static readonly string[] Rigs = { "hero", "kit", "noodle", "pip" };
    readonly Dictionary<string, SkeletonData> _data = new();
    readonly List<(SkeletonInstance s, float w, float h)> _crowd = new();
    int _pending;
    string? _error;
    SkeletonData? _vector;
    int _made;
    double _avgMs;
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    double _last;
    bool _wide;
    // all cores: the batch animates the on-screen characters and builds the draw data on worker threads
    readonly SkeletonBatch _batch = new();
    readonly List<SkeletonInstance> _active = new(), _all = new();
    int _culled, _skipped;
    float _areaX0, _areaX1;

    public bool Ready => _data.Count == Rigs.Length && _vector != null;
    public string Status => _error ?? (Ready
        ? $"{_crowd.Count} in the scene on {_batch.Threads} threads{(_wide ? " (3 screens wide)" : "")} · {_skipped} not animated, {_culled} parts not drawn (off screen) · frame {_avgMs:0.0} ms ({1000 / Math.Max(_avgMs, 0.1):0} fps)"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("+10", () => Add(10)),
        ("+50", () => Add(50)),
        ("+20 chars", () => Add(20, vector: false)),
        ("+10 vector", () => Add(10, vector: true)),
        ("−10", () => { for (int i = 0; i < 10 && _crowd.Count > 0; i++) _crowd.RemoveAt(_crowd.Count - 1); }),
        ("Clear", () => _crowd.Clear()),
        ("Wide", () => _wide = !_wide),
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
                    if (_data.Count == Rigs.Length) Finish();
                }
                catch (Exception e) { _error = $"Could not read {n}: {e.Message}"; }
            }
            Fetch($"anim2d/{n}.pages.json", b => { pages = b; Try(); });
            Fetch($"anim2d/{n}.png", b => { png = b; Try(); });
            Fetch($"anim2d/{n}.rigb", b => { rig = b; Try(); });
        }
        Fetch("anim2d/vector.rigb", b =>
        {
            try { _vector = RigBinary.Read(b); if (_data.Count == Rigs.Length) Finish(); }
            catch (Exception e) { _error = "Could not read the vector props: " + e.Message; }
        });
    }

    void Fetch(string path, Action<byte[]> done) =>
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status == SFileLoadStatus.Success && bytes != null) done(bytes);
            else _error = $"Could not load {p} ({status})";
        });

    void Finish()
    {
        if (_vector == null || _data.Count < Rigs.Length) return;
        _data["pip"].Nested["hero"] = _data["hero"];
        if (_crowd.Count == 0) Add(20);
    }

    void Add(int n, bool? vector = null)
    {
        if (!Ready) return;
        for (int i = 0; i < n; i++)
        {
            int k = vector == true ? 8 + _made++ % 2 : vector == false ? _made++ % 8 : _made++ % 10;
            SkeletonInstance s;
            float w, h;
            switch (k / 2)
            {
                case 0:
                    // the robot's parts are in its "blue" and "orange" skins (the default skin holds only shared pieces)
                    s = new SkeletonInstance(_data["hero"]);
                    s.SetSkin(k % 2 == 0 ? "blue" : "orange"); s.SetSlotsToSetupPose();
                    s.Tracks.Play(0, _data["hero"], "walk", true); w = 260; h = 520; break;
                case 1: s = new SkeletonInstance(_data["kit"]); s.Tracks.Play(0, _data["kit"], k % 2 == 0 ? "idle" : "wave", true); w = 640; h = 640; break;
                case 2: s = new SkeletonInstance(_data["noodle"]); s.Tracks.Play(0, _data["noodle"], "slither", true); w = 640; h = 400; break;
                case 3: s = new SkeletonInstance(_data["pip"]); s.Tracks.Play(0, _data["pip"], "hop", true); w = 640; h = 640; break;
                default: s = new SkeletonInstance(_vector!); s.Tracks.Play(0, _vector!, "spin", true); w = 640; h = 360; break;
            }
            // not all in step: each starts at its own time
            if (s.Tracks.GetCurrent(0) is { } e) e.TrackTime = (_made * 0.137f) % 1.7f;
            _crowd.Add((s, w, h));
        }
    }

    public void Update(float dt)
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        if (_last > 0) _avgMs = _avgMs == 0 ? now - _last : _avgMs * 0.95 + (now - _last) * 0.05;
        _last = now;
        // A character whose last drawn box is off screen is not animated (the runtime skipped drawing it already).
        _skipped = 0;
        _active.Clear();
        foreach (var (s, _, _) in _crowd)
        {
            var b = s.DrawnBounds;
            if (b.Z > b.X && (b.Z < _areaX0 || b.X > _areaX1)) { _skipped++; continue; }
            _active.Add(s);
        }
        _batch.Update(_active, dt);
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (!Ready || _crowd.Count == 0) return;
        // a grid of cells as square as the area allows
        int n = _crowd.Count;
        _areaX0 = x; _areaX1 = x + w;
        float gw = _wide ? w * 3 : w;   // wide: the grid runs on past the right edge
        int cols = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(n * gw / MathF.Max(h, 1))));
        int rows = (n + cols - 1) / cols;
        float cw = gw / cols, ch = h / rows;
        renderer.Begin(viewProj);
        _all.Clear();
        for (int i = 0; i < n; i++)
        {
            var (s, sw, sh) = _crowd[i];
            float scale = MathF.Min(cw * 0.9f / sw, ch * 0.9f / sh);
            int c = i % cols, r = i / cols;
            s.X = x + (c + 0.5f) * cw;
            s.Y = y + h - (r + 1) * ch + ch * 0.05f + (sw == 640 && sh == 360 ? ch * 0.45f - 180 * scale : 0);
            s.ScaleX = scale; s.ScaleY = scale;
            _all.Add(s);
        }
        _batch.Draw(_all, renderer.Batch, updateWorld: true);
        _culled = renderer.Batch.Culled;
        renderer.End();
    }
}
