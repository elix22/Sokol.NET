using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 4: constraints made in the GameEditor. Feet planted by IK while the hip crouches; the front arm aims at the
/// pointer (two-bone IK to a target the game moves); a firefly follows a circular path; a sparkle scrolls behind a clipped
/// window on the belly; touching the head or the body (hit shapes) makes the robot flinch.
/// </summary>
sealed class ConstraintScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _bot;
    readonly SkeletonHits _hits = new();
    bool _crouch;
    string _touched = "nothing yet";
    Vector2? _aimWorld;
    float _orbit;

    public bool Ready => _bot != null;
    public string Status => _error ?? (Ready
        ? $"The arm aims at the pointer · tap the head or body · touched: {_touched}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Crouch", ToggleCrouch),
        ("Flinch", () => Flinch("button")),
    };

    public void Load()
    {
        Fetch("anim2d/rig4.pages.json", b => _pagesJson = b);
        Fetch("anim2d/hero.png", b => _png = b);
        Fetch("anim2d/rig4.rigb", b => _rig = b);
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
            _bot = new SkeletonInstance(_data);
            _bot.SetSkin("orange");
            _bot.SetSlotsToSetupPose();
            _bot.Tracks.Play(0, _data, "idle", true);
            _bot.Tracks.Play(1, _data, "screen", true);
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    void ToggleCrouch()
    {
        if (_bot == null) return;
        _crouch = !_crouch;
        _bot.Tracks.Play(0, _data!, _crouch ? "crouch" : "idle", true).MixDuration = 0.3f;
    }

    void Flinch(string what)
    {
        if (_bot == null) return;
        _touched = what;
        _bot.Tracks.Play(2, _data!, "hit", false).MixDuration = 0f;
        _bot.Tracks.QueueEmpty(2, 0.05f);
    }

    public void Pointer(float x, float y, bool press)
    {
        if (_bot == null) return;
        _aimWorld = new Vector2(x, y);
        if (!press) return;
        _hits.Update(_bot);
        var hit = _hits.HitTest(x, y);
        if (hit != null) Flinch(hit.Value.slot.Data.Name == "hit-head" ? "head" : "body");
    }

    public void Update(float dt)
    {
        if (_bot == null) return;
        _bot.Animate(dt);
        _orbit = (_orbit + dt * 0.2f) % 1f;
        if (_bot.FindConstraint("orbit") is PathConstraint pc) pc.Position = _orbit;
        // The aim target follows the pointer (game code sets the animated pose of a bone no animation keys).
        if (_aimWorld is Vector2 w && _bot.FindBone("aim") is Bone aim)
        {
            var root = _bot.Bones[0];
            var local = new Vector2((w.X - _bot.X) / _bot.ScaleX, (w.Y - _bot.Y) / _bot.ScaleY);
            _ = root;
            aim.Pose.X = local.X; aim.Pose.Y = local.Y;
        }
        _bot.UpdateWorldTransform();
    }

    static readonly float[] QuadUv = new float[8];
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_bot == null) return;
        float scale = MathF.Min(h * 0.8f / 330f, w * 0.5f / 330f);
        float ground = y + h * 0.1f;
        _bot.X = x + w * 0.5f; _bot.Y = ground; _bot.ScaleX = scale; _bot.ScaleY = scale;
        _bot.UpdateWorldTransform();
        renderer.Begin(viewProj);
        Span<float> floor = stackalloc float[] { x, y, x + w, y, x + w, ground + 3 * scale, x, ground + 3 * scale };
        renderer.Batch.AddTriangles(null, BlendState.Normal, floor, QuadUv, QuadIx, new Rgba(0.7f, 0.76f, 0.86f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_bot);
        renderer.End();
    }
}
