using System;
using System.Collections.Generic;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 14: the blend modes a fixed blend state cannot do, drawn through layers (made in the GameEditor by
/// art/author_blend.py): thirteen glass discs drifting over a striped sunset, each in one mode (overlay, darken, lighten,
/// colour dodge, colour burn, hard light, soft light, difference, exclusion; hue, saturation, colour, luminosity). The
/// renderer draws the batch into its own canvas before the frame's pass (<see cref="SkeletonRenderer.Prepare"/>): one
/// layer pass per disc in principle, discs that do not overlap sharing a round of three passes; only their boxes take part. "+4" adds copies to watch the frame time.
/// </summary>
sealed class BlendScene : IShowcaseScene
{
    string? _error;
    SkeletonData? _data;
    readonly List<SkeletonInstance> _all = new();
    bool _playing = true;
    int _passes;

    public bool Ready => _all.Count > 0;
    public string Status => _error ?? (Ready ? $"{_all.Count} {(_all.Count == 1 ? "copy" : "copies")} · {_passes} layer rounds · {(_playing ? "drifting" : "still")}" : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("+4", Add4),
        ("Pause", () => _playing = !_playing),
    };

    public void Load() =>
        SFilesystem.LoadFileAsync("anim2d/blend.rigb", (p, bytes, status) =>
        {
            if (status != SFileLoadStatus.Success || bytes == null) { _error = $"Could not load {p} ({status})"; return; }
            try
            {
                _data = RigBinary.Read(bytes);
                _all.Add(Make(0));
            }
            catch (Exception e) { _error = "Could not read the blend modes: " + e.Message; }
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
        for (int i = 0; i < 4; i++) _all.Add(Make((_all.Count * 0.61f) % 4f));
    }

    public void Update(float dt)
    {
        float step = _playing ? dt : 0;
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_all);
        for (int i = 0; i < all.Length; i++) all[i].Animate(step);
    }

    /// <summary>Before the frame's pass: the batch made and drawn into the renderer's canvas (layers need passes of their own).</summary>
    public void Prepare(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h, float pixelsW, float pixelsH)
    {
        if (_all.Count == 0) return;
        int n = _all.Count;
        int cols = Math.Clamp((int)MathF.Round(MathF.Sqrt(n * (w / 640f) / (h / 360f))), 1, n);
        int rows = (n + cols - 1) / cols;
        float cellW = w / cols, cellH = h / rows;
        float scale = MathF.Min(cellW * 0.94f / 640f, cellH * 0.94f / 360f);
        renderer.Begin(viewProj, pixelsW, pixelsH);
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_all);
        for (int i = 0; i < all.Length; i++)
        {
            var s = all[i];
            float cx = x + cellW * (i % cols + 0.5f), cy = y + cellH * (i / cols + 0.5f);
            s.X = cx; s.Y = cy - 180 * scale;
            s.ScaleX = scale; s.ScaleY = scale;
            s.UpdateWorldTransform();
            renderer.Draw(s);
        }
        renderer.Prepare();
        _passes = renderer.LayerRounds;
        _prepared = true;
    }

    bool _prepared;

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (!_prepared) return;
        _prepared = false;
        renderer.End();
    }
}
