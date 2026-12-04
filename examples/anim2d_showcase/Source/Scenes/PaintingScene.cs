using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 2: a character made from a layered painting (Editor/anim2d/kit.ora) with the GameEditor's Import Layers, and
/// animated in its Skeleton panel. The game loads only the editor's export (kit.rigb and its texture page).
/// </summary>
sealed class PaintingScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _kit;
    bool _waving;
    int _jumps;

    public bool Ready => _kit != null;
    public string Status => _error ?? (Ready
        ? $"From a layered painting · track 0: {_kit!.Tracks.GetCurrent(0)?.Animation.Name ?? "none"} · track 1: {(_waving ? "wave" : "none")} · jumps: {_jumps}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Idle", () => _kit?.Tracks.Play(0, _data!, "idle", true)),
        ("Wave", ToggleWave),
        ("Jump", Jump),
    };

    public void Load()
    {
        Fetch("anim2d/kit.pages.json", b => _pagesJson = b);
        Fetch("anim2d/kit.png", b => _png = b);
        Fetch("anim2d/kit.rigb", b => _rig = b);
    }

    void Fetch(string path, Action<byte[]> done) =>
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status == SFileLoadStatus.Success && bytes != null) { done(bytes); TryBuild(); }
            else _error = $"Could not load {p} ({status})";
        });

    void TryBuild()
    {
        if (_pagesJson == null || _png == null || _rig == null || _data != null) return;
        try
        {
            var pages = TexturePages.Read(_pagesJson);
            PageTextures.Load(pages.Pages[0], _png);
            _data = RigBinary.Read(_rig, pages);
            _kit = new SkeletonInstance(_data);
            _kit.Tracks.Mixes.DefaultMix = 0.2f;
            _kit.Tracks.Play(0, _data, "idle", true);
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    void ToggleWave()
    {
        if (_kit == null) return;
        _waving = !_waving;
        if (_waving) _kit.Tracks.Play(1, _data!, "wave", true).MixDuration = 0.25f;
        else _kit.Tracks.PlayEmpty(1, 0.25f);
    }

    void Jump()
    {
        if (_kit == null) return;
        _jumps++;
        _kit.Tracks.Play(0, _data!, "jump", false);
        _kit.Tracks.Queue(0, _data!, "idle", true);
    }

    public void Update(float dt) => _kit?.Update(dt);

    static readonly float[] QuadUv = { 0, 1, 1, 1, 1, 0, 0, 0 };
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_kit == null) return;
        // The painting is 640 units tall; the cat about 480 of it, with room for the jump.
        float scale = MathF.Min(h * 0.62f / 480f, w * 0.6f / 400f);
        float ground = y + h * 0.1f;
        _kit.X = x + w * 0.5f; _kit.Y = ground - 70 * scale;
        _kit.ScaleX = scale; _kit.ScaleY = scale;
        _kit.UpdateWorldTransform();
        renderer.Begin(viewProj);
        Span<float> floor = stackalloc float[] { x, y, x + w, y, x + w, ground, x, ground };
        renderer.Batch.AddTriangles(null, BlendState.Normal, floor, QuadUv, QuadIx, new Rgba(0.55f, 0.72f, 0.5f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_kit);
        renderer.End();
    }
}
