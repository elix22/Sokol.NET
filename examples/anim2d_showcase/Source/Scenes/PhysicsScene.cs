using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 5: a bunny whose ears and scarf have physics, set up in the GameEditor (Aim to point the chain bones, then Add
/// Physics per bone), a "mood" slider that shows the ear-droop animation at a time the game sets, and a little robot (the
/// scene 1 skeleton) riding on its head as a nested skeleton with its own animation. The game only plays animations, moves
/// the character and tells it so (PhysicsMove), turns the wind and sets the mood.
/// </summary>
sealed class PhysicsScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig, _heroPages, _heroPng, _heroRig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _pip;
    bool _walking, _wind, _physics = true;
    float _walkX, _dir = 1, _time, _lastScale = 1;
    int _mood;                       // 0 happy, 1 unsure, 2 sad
    SliderConstraint? _moodSlider;
    static readonly string[] Moods = { "happy", "unsure", "sad" };

    public bool Ready => _pip != null;
    public string Status => _error ?? (Ready
        ? $"Physics {(_physics ? "on" : "off")} · wind {(_wind ? "on" : "off")} · {(_walking ? "walking" : "standing")} · {Moods[_mood]}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Hop", () => { _pip?.Tracks.Play(0, _data!, "hop", false); _pip?.Tracks.Queue(0, _data!, "idle", true); }),
        ("Shake", () => { _pip?.Tracks.Play(1, _data!, "shake", false); _pip?.Tracks.QueueEmpty(1, 0.1f); }),
        ("Walk", () => _walking = !_walking),
        ("Wind", () => _wind = !_wind),
        ("Mood", () => _mood = (_mood + 1) % Moods.Length),
        ("Physics", TogglePhysics),
    };

    void TogglePhysics()
    {
        if (_pip == null) return;
        _physics = !_physics;
        _pip.PhysicsMode = _physics ? PhysicsMode.Reset : PhysicsMode.Skip;
    }

    public void Load()
    {
        Fetch("anim2d/pip.pages.json", b => _pagesJson = b);
        Fetch("anim2d/pip.png", b => _png = b);
        Fetch("anim2d/pip.rigb", b => _rig = b);
        // The rider: scene 1's robot, shown inside the bunny's "rider" slot.
        Fetch("anim2d/hero.pages.json", b => _heroPages = b);
        Fetch("anim2d/hero.png", b => _heroPng = b);
        Fetch("anim2d/hero.rigb", b => _heroRig = b);
    }

    void Fetch(string path, Action<byte[]> done) =>
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status == SFileLoadStatus.Success && bytes != null) { done(bytes); TryBuild(); }
            else _error = $"Could not load {p} ({status})";
        });

    void TryBuild()
    {
        if (_pagesJson == null || _png == null || _rig == null || _heroPages == null || _heroPng == null || _heroRig == null || _data != null) return;
        try
        {
            var pages = TexturePages.Read(_pagesJson);
            PageTextures.Load(pages.Pages[0], _png);
            _data = RigBinary.Read(_rig, pages);
            var heroPages = TexturePages.Read(_heroPages);
            PageTextures.Load(heroPages.Pages[0], _heroPng);
            _data.Nested["hero"] = RigBinary.Read(_heroRig, heroPages);
            _pip = new SkeletonInstance(_data);
            _pip.Tracks.Mixes.DefaultMix = 0.15f;
            _pip.Tracks.Play(0, _data, "idle", true);
            _moodSlider = _pip.FindConstraint("mood") as SliderConstraint;
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    public void Update(float dt)
    {
        if (_pip == null) return;
        _time += dt;
        if (_walking)
        {
            // Walk back and forth across the stage (in skeleton units); turning round mirrors the bunny.
            float step = 160 * dt * _dir;
            _walkX += step;
            if (MathF.Abs(_walkX) > 260) { _walkX = 260 * MathF.Sign(_walkX); _dir = -_dir; }
            // Tell physics the bunny moved, so the ears and scarf trail behind (world units).
            _pip.PhysicsMove(step * _lastScale, 0);
        }
        // Wind gusts from the left while it is on; none while off.
        _pip.WindX = _wind ? 0.7f + 0.3f * MathF.Sin(_time * 2.3f) : 0f;
        // The mood eases to its slider time (0 ears up, 1 ears down); physics makes the ears bounce as they settle.
        if (_moodSlider != null)
        {
            float target = _mood * 0.5f;
            _moodSlider.Time += (target - _moodSlider.Time) * MathF.Min(1f, dt * 6f);
        }
        _pip.Update(dt);
    }

    static readonly float[] QuadUv = new float[8];
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_pip == null) return;
        // The painting is 640 units square; the bunny about 560 tall with the hop, and walks 260 either side.
        float scale = MathF.Min(h * 0.75f / 640f, w * 0.9f / 820f);
        _lastScale = scale;
        float ground = y + h * 0.12f;
        _pip.X = x + w * 0.5f + _walkX * scale;
        _pip.Y = ground - 50 * scale;   // the feet sit 50 units above the painting's bottom
        _pip.ScaleX = scale * (_walking && _dir < 0 ? -1 : 1);
        _pip.ScaleY = scale;
        _pip.UpdateWorldTransform();
        renderer.Begin(viewProj);
        Span<float> floor = stackalloc float[] { x, y, x + w, y, x + w, ground, x, ground };
        renderer.Batch.AddTriangles(null, BlendState.Normal, floor, QuadUv, QuadIx, new Rgba(0.62f, 0.78f, 0.56f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_pip);
        renderer.End();
    }
}
