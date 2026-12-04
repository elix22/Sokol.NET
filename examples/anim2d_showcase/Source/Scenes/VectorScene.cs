using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 9: a landscape drawn only with vector shapes, made in the GameEditor (art/author_vector.py): gradients (linear,
/// radial), a soft glow, curved paths, dashes, a trimmed ring, an even-odd cut, strokes with round joins and caps, shapes
/// riding bones (the windmill's blades turn, the flower sways). Zoom shows the edges stay smooth: the shapes are made
/// again for the new size, the gradients are drawn per pixel by the GPU.
/// </summary>
sealed class VectorScene : IShowcaseScene
{
    byte[]? _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _land;
    float _zoom = 1;
    bool _playing = true;

    public bool Ready => _land != null;
    public string Status => _error ?? (Ready ? $"zoom {_zoom:0.#}x · {(_playing ? "turning" : "still")}" : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Zoom in", () => _zoom = MathF.Min(_zoom * 1.5f, 6)),
        ("Zoom out", () => _zoom = MathF.Max(_zoom / 1.5f, 1)),
        ("Pause", () => _playing = !_playing),
    };

    public void Load() =>
        SFilesystem.LoadFileAsync("anim2d/vector.rigb", (p, bytes, status) =>
        {
            if (status != SFileLoadStatus.Success || bytes == null) { _error = $"Could not load {p} ({status})"; return; }
            _rig = bytes;
            try
            {
                _data = RigBinary.Read(_rig);
                _land = new SkeletonInstance(_data);
                _land.Tracks.Play(0, _data, "spin", true);
            }
            catch (Exception e) { _error = "Could not read the landscape: " + e.Message; }
        });

    public void Update(float dt)
    {
        if (_land == null) return;
        _land.Animate(_playing ? dt : 0);
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_land == null) return;
        // The landscape is 640 x 360 units; fitted with a margin, then zoomed on the windmill.
        float scale = MathF.Min(w * 0.94f / 640f, h * 0.94f / 360f) * _zoom;
        float fx = _zoom > 1 ? 150 : 0, fy = _zoom > 1 ? 200 - 180 : 0;      // zoom towards the windmill's hub
        _land.X = x + w * 0.5f + fx * scale; _land.Y = y + h * 0.5f - (180 + fy) * scale;
        _land.ScaleX = scale; _land.ScaleY = scale;
        _land.UpdateWorldTransform();
        renderer.Begin(viewProj);
        renderer.Draw(_land);
        renderer.End();
    }
}
