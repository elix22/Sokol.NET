using System;
using System.Collections.Generic;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 15: text (plan M9), made in the GameEditor by art/author_text.py: a title whose letters a keyed modifier lifts in a
/// wave, a Hebrew and an Arabic paragraph mixed with English and numbers (right to left, wrapped in boxes), a counter line
/// this code sets once a second (each copy its own words), words running round a turning wheel, text shrunk to fit and text
/// cut with an ellipsis. The letters come from the runtime's built-in fonts. "+4" adds copies; zoom shows the edges close up.
/// </summary>
sealed class TextScene : IShowcaseScene
{
    string? _error;
    SkeletonData? _data;
    readonly List<SkeletonInstance> _all = new();
    float _zoom = 1, _clock;
    int _seconds;
    bool _playing = true;

    public bool Ready => _all.Count > 0;
    public string Status => _error ?? (Ready ? $"{_all.Count} {(_all.Count == 1 ? "copy" : "copies")} · zoom {_zoom:0.#}x · {(_playing ? "playing" : "still")}" : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("+4", Add4),
        ("Zoom in", () => _zoom = MathF.Min(_zoom * 1.5f, 8)),
        ("Zoom out", () => _zoom = MathF.Max(_zoom / 1.5f, 1)),
        ("Pause", () => _playing = !_playing),
    };

    public void Load() =>
        SFilesystem.LoadFileAsync("anim2d/text.rigb", (p, bytes, status) =>
        {
            if (status != SFileLoadStatus.Success || bytes == null) { _error = $"Could not load {p} ({status})"; return; }
            try
            {
                _data = RigBinary.Read(bytes);
                _all.Add(Make(0));
                Count();
            }
            catch (Exception e) { _error = "Could not read the text scene: " + e.Message; }
        });

    SkeletonInstance Make(float startAt)
    {
        var s = new SkeletonInstance(_data!);
        var e = s.Tracks.Play(0, _data!, "live", true);
        e.TrackTime = startAt;
        return s;
    }

    void Add4()
    {
        if (_data == null) return;
        for (int i = 0; i < 4; i++) _all.Add(Make((_all.Count * 0.53f) % 4f));
        Count();
    }

    /// <summary>Each copy's counter line: its own words (a game sets text this way, or through a data binding).</summary>
    void Count()
    {
        for (int i = 0; i < _all.Count; i++)
        {
            var slot = _all[i].FindSlot("counter");
            slot?.SetText($"Copy {i + 1} of {_all.Count} · {_seconds} s");
        }
    }

    public void Update(float dt)
    {
        float step = _playing ? dt : 0;
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_all);
        for (int i = 0; i < all.Length; i++) all[i].Animate(step);
        _clock += step;
        if (_clock >= 1) { _clock -= 1; _seconds++; Count(); }
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_all.Count == 0) return;
        int n = _all.Count;
        int cols = Math.Clamp((int)MathF.Round(MathF.Sqrt(n * (w / 640f) / (h / 360f))), 1, n);
        int rows = (n + cols - 1) / cols;
        float cellW = w / cols, cellH = h / rows;
        float scale = MathF.Min(cellW * 0.94f / 640f, cellH * 0.94f / 360f) * (n == 1 ? _zoom : 1);
        renderer.Begin(viewProj);
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_all);
        for (int i = 0; i < all.Length; i++)
        {
            var s = all[i];
            float cx = x + cellW * (i % cols + 0.5f), cy = y + cellH * (i / cols + 0.5f);
            // zoomed: towards the Hebrew paragraph
            float fx = n == 1 && _zoom > 1 ? -155 : 0, fy = n == 1 && _zoom > 1 ? 50 : 0;
            s.X = cx + fx * scale; s.Y = cy - (180 + fy) * scale;
            s.ScaleX = scale; s.ScaleY = scale;
            s.UpdateWorldTransform();
            renderer.Draw(s);
        }
        renderer.End();
    }
}
