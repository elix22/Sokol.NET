using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 16: layout and scrolling (plan M10), made in the GameEditor by art/author_layout.py: one file laid out on a
/// 360-wide phone, on a tablet, or on the whole area - a header (a title filling it, a badge), a carousel that goes round
/// without end and snaps, tags that wrap, a grid of numbers, and a list of 1000 rows of which only those in sight exist.
/// Drag or wheel to scroll (the page, the list, the carousel); "Scroll list" jumps the list on (for devices without a finger).
/// </summary>
sealed class LayoutScene : IShowcaseScene
{
    string? _error;
    byte[]? _page, _row;
    SkeletonInstance? _s;
    DataInstance? _data;
    int _mode;                 // 0 phone, 1 tablet, 2 the area
    float _clock, _scale = 1;
    bool _pressed;
    static readonly (string name, float w, float h)[] Modes = { ("phone 360 × 640", 360, 640), ("tablet 1024 × 768", 1024, 768), ("the whole area", 0, 0) };

    public bool Ready => _s != null;
    public string Status => _error ?? (_s is { } s && s.FindSlot("rows") is { } rows
        ? $"{Modes[_mode].name} · list rows {rows.RepeatFirst + 1}-{rows.RepeatFirst + rows.Repeats.Count} of {rows.RepeatTotal} ({rows.Repeats.Count} made) · page scroll {s.Layout!.Scroll(0).Offset:0}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Phone", () => _mode = 0),
        ("Tablet", () => _mode = 1),
        ("Fill", () => _mode = 2),
        ("Scroll list", () => { if (_s?.FindBone("list") is { } b) _s.Layout!.Scroll(b.Data.Index).Velocity += 1600; }),
        ("Spin carousel", () => { if (_s?.FindBone("carousel") is { } b) _s.Layout!.Scroll(b.Data.Index).Velocity += 900; }),
    };

    public void Load()
    {
        SFilesystem.LoadFileAsync("anim2d/layout.rigb", (p, bytes, status) => { if (bytes == null) _error = $"Could not load {p} ({status})"; else { _page = bytes; Make(); } });
        SFilesystem.LoadFileAsync("anim2d/row.rigb", (p, bytes, status) => { if (bytes == null) _error = $"Could not load {p} ({status})"; else { _row = bytes; Make(); } });
    }

    void Make()
    {
        if (_page == null || _row == null || _s != null) return;
        try
        {
            var data = RigBinary.Read(_page);
            data.Nested["row"] = RigBinary.Read(_row);
            _s = new SkeletonInstance(data);
            var model = data.DataModels.Find(m => m.Name == "page")!;
            _data = new DataInstance(_s, model, null);
        }
        catch (Exception e) { _error = "Could not read the layout scene: " + e.Message; }
    }

    public void Update(float dt)
    {
        if (_s == null) return;
        _clock += dt;
        _data!.Apply(dt);
        _s.Animate(dt);
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_s == null) return;
        // the screen the layout fills, shrunk (never grown) to fit the area, its top left placed so it is centred
        var (_, mw, mh) = Modes[_mode];
        if (mw == 0) { mw = w; mh = h; }
        _scale = MathF.Min(1, MathF.Min(w / mw, h / mh));
        _s.LayoutWidth = mw; _s.LayoutHeight = mh;
        _s.ScaleX = _s.ScaleY = _scale;
        _s.X = x + (w - mw * _scale) / 2;
        _s.Y = y + h - (h - mh * _scale) / 2;
        _s.UpdateWorldTransform();
        renderer.Begin(viewProj);
        renderer.Draw(_s);
        renderer.End();
    }

    public void Pointer(float x, float y, bool press)
    {
        if (_s?.Layout is not { } lay) return;
        if (press) { _pressed = true; lay.Pointer(x, y, StateMachineInstance.PointerPhase.Down, _clock); }
        else if (_pressed) lay.Pointer(x, y, StateMachineInstance.PointerPhase.Move, _clock);
    }

    public void PointerUp(float x, float y)
    {
        if (!_pressed || _s?.Layout is not { } lay) return;
        _pressed = false;
        lay.Pointer(x, y, StateMachineInstance.PointerPhase.Up, _clock);
    }

    public void Wheel(float x, float y, float dy) => _s?.Layout?.Wheel(x, y, dy);
}
