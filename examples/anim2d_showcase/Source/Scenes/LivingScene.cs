using System;
using System.Collections.Generic;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 13: vector shapes that keys and bones change, made in the GameEditor (art/author_living.py): a jellyfish whose
/// tentacles are paths bent by bone chains, its head breathing (size keys) and its gradient tinted (colour keys); a spinner
/// (trim keys), a blob tweened into a star and back (path keys), a lamp changing colour, marching dashes. Each copy keeps
/// its own values: the shared shapes are never changed. "+8" adds copies at other times to watch the frame time.
/// </summary>
sealed class LivingScene : IShowcaseScene
{
    string? _error;
    SkeletonData? _data;
    readonly List<SkeletonInstance> _all = new();
    float _zoom = 1;
    bool _playing = true;

    public bool Ready => _all.Count > 0;
    public string Status => _error ?? (Ready ? $"{_all.Count} {(_all.Count == 1 ? "copy" : "copies")} · zoom {_zoom:0.#}x · {(_playing ? "alive" : "still")}" : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("+8", Add8),
        ("Zoom in", () => _zoom = MathF.Min(_zoom * 1.5f, 6)),
        ("Zoom out", () => _zoom = MathF.Max(_zoom / 1.5f, 1)),
        ("Pause", () => _playing = !_playing),
    };

    public void Load() =>
        SFilesystem.LoadFileAsync("anim2d/living.rigb", (p, bytes, status) =>
        {
            if (status != SFileLoadStatus.Success || bytes == null) { _error = $"Could not load {p} ({status})"; return; }
            try
            {
                _data = RigBinary.Read(bytes);
                _all.Add(Make(0));
            }
            catch (Exception e) { _error = "Could not read the living shapes: " + e.Message; }
        });

    SkeletonInstance Make(float startAt)
    {
        var s = new SkeletonInstance(_data!);
        var e = s.Tracks.Play(0, _data!, "live", true);
        e.TrackTime = startAt;
        return s;
    }

    void Add8()
    {
        if (_data == null) return;
        // each copy starts at another moment of the loop, so they differ
        for (int i = 0; i < 8; i++) _all.Add(Make((_all.Count * 0.37f) % 2f));
    }

    public void Update(float dt)
    {
        float step = _playing ? dt : 0;
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_all);
        for (int i = 0; i < all.Length; i++) all[i].Animate(step);
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_all.Count == 0) return;
        // one panel (640 x 360 units) fitted with a margin; copies in a grid that fills the area
        int n = _all.Count;
        // columns for cells about the panel's shape: one copy fills the area, more share it
        int cols = Math.Clamp((int)MathF.Round(MathF.Sqrt(n * (w / 640f) / (h / 360f))), 1, n);
        int rows = (n + cols - 1) / cols;
        float cellW = w / cols, cellH = h / rows;
        float scale = MathF.Min(cellW * 0.94f / 640f, cellH * 0.94f / 360f) * (n == 1 ? _zoom : 1);
        float fx = n == 1 && _zoom > 1 ? 150 : 0, fy = n == 1 && _zoom > 1 ? 30 : 0;   // zoom towards the jellyfish
        renderer.Begin(viewProj);
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_all);
        for (int i = 0; i < all.Length; i++)
        {
            var s = all[i];
            float cx = x + cellW * (i % cols + 0.5f), cy = y + cellH * (i / cols + 0.5f);
            s.X = cx + fx * scale; s.Y = cy - (180 + fy) * scale;
            s.ScaleX = scale; s.ScaleY = scale;
            s.UpdateWorldTransform();
            renderer.Draw(s);
        }
        renderer.End();
    }
}
