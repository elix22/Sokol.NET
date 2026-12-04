using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>A live scene of the showcase: drawn by the GPU beneath the scene page's controls.</summary>
interface IShowcaseScene
{
    /// <summary>Starts loading; called once when the scene is first opened.</summary>
    void Load();
    bool Ready { get; }
    string Status { get; }
    /// <summary>Control buttons: label and action, shown above the scene.</summary>
    (string label, Action action)[] Controls { get; }
    void Update(float dt);
    /// <summary>Draws into the open pass. The area is in logical pixels, origin bottom-left.</summary>
    void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float areaX, float areaY, float areaW, float areaH);
    /// <summary>A pointer in the scene area (logical pixels, origin bottom-left): pressed, moved while pressed, or hovering.</summary>
    void Pointer(float x, float y, bool press) { }
    /// <summary>The pointer released (a mouse button, a finger lifted), in the same space.</summary>
    void PointerUp(float x, float y) { }
    /// <summary>
    /// Before the frame's pass begins (no pass open): for work that needs passes of its own, such as blend modes drawn
    /// through layers. The area as for Draw; the window in pixels.
    /// </summary>
    void Prepare(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h, float pixelsW, float pixelsH) { }
    /// <summary>A mouse wheel over the scene area (same space; dy positive: down).</summary>
    void Wheel(float x, float y, float dy) { }
}

/// <summary>Scene 1: bones, images, skin swaps, mixing on tracks, events, two-colour tint, blend modes.</summary>
sealed class BasicsScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rigJson;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _left, _right;
    int _steps;
    bool _walking, _waving;
    TexturePages? _pages;

    public bool Ready => _left != null;
    public string Status => _error ?? (Ready
        ? $"Track 0: {(_walking ? "walk" : "idle")}   Track 1: {(_waving ? "wave" : "none")}   Steps heard: {_steps}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Idle", () => SetWalk(false)),
        ("Walk", () => SetWalk(true)),
        ("Wave", ToggleWave),
        ("Hit", Hit),
        ("Sparkle", Sparkle),
        ("Swap skins", SwapSkins),
    };

    public void Load()
    {
        Fetch("anim2d/hero.pages.json", b => _pagesJson = b);
        Fetch("anim2d/hero.png", b => _png = b);
        Fetch("anim2d/hero.rigb", b => _rigJson = b);   // exported by the GameEditor's Skeleton panel
    }

    void Fetch(string path, Action<byte[]> done)
    {
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status == SFileLoadStatus.Success && bytes != null) { done(bytes); TryBuild(); }
            else _error = $"Could not load {p} ({status})";
        });
    }

    void TryBuild()
    {
        if (_pagesJson == null || _png == null || _rigJson == null || _data != null) return;
        try
        {
            _pages = TexturePages.Read(_pagesJson);
            PageTextures.Load(_pages.Pages[0], _png);
            _data = RigBinary.Read(_rigJson, _pages);
            var mixes = new MixTable { DefaultMix = 0.25f };
            mixes.Set(_data, "idle", "walk", 0.35f);
            _left = Make("blue", mixes, 1f);
            _right = Make("orange", mixes, -1f);
            SetWalk(false);
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    SkeletonInstance Make(string skin, MixTable mixes, float facing)
    {
        var s = new SkeletonInstance(_data!);
        s.Tracks.Mixes = mixes;
        s.SetSkin(skin);
        s.SetSlotsToSetupPose();
        s.ScaleX = facing;
        s.Tracks.EventFired += (e, ev) => { if (ev.Data.Name == "step") _steps++; };
        return s;
    }

    void Each(Action<SkeletonInstance> a) { if (_left != null) a(_left); if (_right != null) a(_right); }

    void SetWalk(bool walk)
    {
        _walking = walk;
        Each(s => s.Tracks.Play(0, _data!, walk ? "walk" : "idle", loop: true));
    }

    void ToggleWave()
    {
        _waving = !_waving;
        Each(s =>
        {
            if (_waving) s.Tracks.Play(1, _data!, "wave", loop: true).MixDuration = 0.3f;
            else s.Tracks.PlayEmpty(1, 0.3f);
        });
    }

    void Hit() => Each(s => { s.Tracks.Play(2, _data!, "hit", loop: false).MixDuration = 0f; s.Tracks.QueueEmpty(2, 0.05f); });

    void Sparkle() => Each(s => { s.Tracks.Play(3, _data!, "sparkle", loop: false).MixDuration = 0f; s.Tracks.QueueEmpty(3, 0f); });

    void SwapSkins() => Each(s => s.SetSkin(s.Skin?.Name == "blue" ? "orange" : "blue"));

    public void Update(float dt) => Each(s => s.Update(dt));

    static readonly float[] QuadUv = { 0, 1, 1, 1, 1, 0, 0, 0 };
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_left == null || _right == null) return;
        // The character is about 300 units tall; fit two of them side by side.
        float scale = MathF.Min(h * 0.82f / 300f, w * 0.42f / 200f);
        float ground = y + h * 0.08f;
        _left.X = x + w * 0.3f; _right.X = x + w * 0.7f;
        _left.Y = _right.Y = ground;
        _left.ScaleX = scale; _left.ScaleY = scale;
        _right.ScaleX = -scale; _right.ScaleY = scale;
        _left.UpdateWorldTransform(); _right.UpdateWorldTransform();

        renderer.Begin(viewProj);
        // A floor so the multiplied shadow has something light to darken.
        Span<float> floor = stackalloc float[] { x, y, x + w, y, x + w, ground + 4 * scale, x, ground + 4 * scale };
        renderer.Batch.AddTriangles(null, BlendState.Normal, floor, QuadUv, QuadIx,
            new Rgba(0.78f, 0.8f, 0.86f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_left);
        renderer.Draw(_right);
        renderer.End();
    }
}
