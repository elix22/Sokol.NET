using System;
using System.Collections.Generic;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 11: drawings imported from SVG files (art/make_drawings.py): eight public-domain drawings - one with a blurred
/// belly, one coloured by a style sheet, one of 303 shapes, one cut by a clip path - and a framed photo whose picture
/// was embedded in the file. Each bobs and sways at its own pace, so all its shapes move every frame (the costly case);
/// "Still" stops them (unchanged shapes are then copied, not made again). "+9" adds another set; the status shows the
/// frame time, measured here.
/// </summary>
sealed class DrawingsScene : IShowcaseScene
{
    static readonly string[] Names = { "penguin", "clown", "owl", "sweet", "leopard", "parrot", "donut", "tomato", "photo" };
    readonly Dictionary<string, SkeletonData> _data = new();
    readonly Dictionary<string, (float cx, float cy, float w, float h)> _box = new();
    readonly List<(SkeletonInstance s, string name, float phase)> _shown = new();
    readonly List<SkeletonInstance> _all = new();
    readonly SkeletonBatch _batch = new();
    string? _error;
    bool _moving = true;
    float _time, _zoom = 1;
    int _vertices, _gpuVertices;
    double _avgMs, _last;
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    public bool Ready => _data.Count == Names.Length;
    public string Status => _error ?? (Ready
        ? $"{_shown.Count} drawings · {_vertices / 1000}k vertices made, {_gpuVertices / 1000}k kept on the GPU · {(_moving ? "moving" : "still")} · frame {_avgMs:0.0} ms ({1000 / Math.Max(_avgMs, 0.1):0} fps)"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("+9", () => Add()),
        ("−9", () => { for (int i = 0; i < Names.Length && _shown.Count > Names.Length; i++) _shown.RemoveAt(_shown.Count - 1); }),
        ("Still", () => _moving = !_moving),
        ("Zoom", () => _zoom = _zoom >= 4 ? 1 : _zoom * 2),
    };

    public void Load()
    {
        foreach (var name in Names)
        {
            string n = name;
            Fetch($"anim2d/drawings/{n}.rigb", rig =>
            {
                if (n != "photo") { Finish(n, RigBinary.Read(rig)); return; }
                // the photo's picture: its texture page
                byte[]? pages = null, png = null;
                void Try()
                {
                    if (pages == null || png == null) return;
                    var tp = TexturePages.Read(pages);
                    PageTextures.Load(tp.Pages[0], png);
                    Finish(n, RigBinary.Read(rig, tp));
                }
                Fetch("anim2d/drawings/photo.pages.json", b => { pages = b; Try(); });
                Fetch("anim2d/drawings/photo.png", b => { png = b; Try(); });
            });
        }
    }

    void Fetch(string path, Action<byte[]> done) =>
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status != SFileLoadStatus.Success || bytes == null) { _error = $"Could not load {p} ({status})"; return; }
            try { done(bytes); }
            catch (Exception e) { _error = $"Could not read {p}: {e.Message}"; }
        });

    void Finish(string name, SkeletonData data)
    {
        // each drawing's box at scale 1: where it sits and how big it is, to fit it in its cell
        var s = new SkeletonInstance(data);
        s.UpdateWorldTransform();
        s.GetBounds(out var x0, out var y0, out var x1, out var y1);
        _data[name] = data;
        _box[name] = ((x0 + x1) / 2, (y0 + y1) / 2, MathF.Max(x1 - x0, 1), MathF.Max(y1 - y0, 1));
        if (Ready && _shown.Count == 0) { Add(); for (; _pendingSets > 0; _pendingSets--) Add(); }
    }

    int _pendingSets;

    void Add()
    {
        if (!Ready) { _pendingSets++; return; }     // pressed while loading: added once the drawings are in
        foreach (var n in Names) _shown.Add((new SkeletonInstance(_data[n]), n, _shown.Count * 0.61f));
    }

    public void Update(float dt)
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        if (_last > 0) _avgMs = _avgMs == 0 ? now - _last : _avgMs * 0.95 + (now - _last) * 0.05;
        _last = now;
        if (_moving) _time += dt;
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (!Ready || _shown.Count == 0) return;
        int n = _shown.Count;
        int cols = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(n * w / MathF.Max(h, 1))));
        int rows = (n + cols - 1) / cols;
        float cw = w * _zoom / cols, ch = h * _zoom / rows;
        _all.Clear();
        for (int i = 0; i < n; i++)
        {
            var (s, name, phase) = _shown[i];
            var b = _box[name];
            float scale = MathF.Min(cw * 0.82f / b.w, ch * 0.82f / b.h);
            // a gentle bob and sway, each at its own pace
            float t = _time * 1.3f + phase;
            int c = i % cols, r = i / cols;
            float px = x + (c + 0.5f) * cw, py = y + h - (r + 0.5f) * ch + MathF.Sin(t * 2) * ch * 0.04f;
            float turn = MathF.Sin(t) * 6;
            s.Bones[0].Pose.Rotation = turn;             // the drawing's root bone sways
            s.ScaleX = scale * (1 + MathF.Sin(t * 1.7f) * 0.03f); s.ScaleY = scale;
            // the box's centre at the cell's centre (turned with the drawing)
            float rr = turn * MathF.PI / 180, cos = MathF.Cos(rr), sin = MathF.Sin(rr);
            float ox = b.cx * s.ScaleX, oy = b.cy * s.ScaleY;
            s.X = px - (ox * cos - oy * sin); s.Y = py - (ox * sin + oy * cos);
            _all.Add(s);
        }
        renderer.Begin(viewProj);
        _batch.Draw(_all, renderer.Batch, updateWorld: true);
        _vertices = renderer.Batch.VertexCount; _gpuVertices = renderer.Batch.StaticVertices;
        renderer.End();
    }
}
