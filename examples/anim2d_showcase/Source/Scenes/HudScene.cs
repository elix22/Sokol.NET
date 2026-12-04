using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;
using static Anim2D.StateMachineInstance;

/// <summary>
/// Scene 7: a game HUD made in the GameEditor (art/author_hud.py) and driven by data: the game sets "health" and
/// "tint" and reads "choice"; the bar, its colour and the menu selector follow through bindings, and the menu's buttons
/// answer touch through the file's own listeners. Nothing allocates per frame.
/// </summary>
sealed class HudScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _hud;
    StateMachineInstance? _menu;
    DataInstance? _bound;
    float _health = 1;
    string _chosen = "nothing yet";
    int _taps;
    static readonly string[] Choices = { "play", "shop", "quit" };

    public bool Ready => _menu != null;
    public string Status => _error ?? (Ready ? $"health {_health * 100:0}% · menu choice: {_chosen} · taps on the menu: {_taps}" : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Damage", () => SetHealth(_health - 0.2f)),
        ("Heal", () => SetHealth(_health + 0.2f)),
    };

    void SetHealth(float h)
    {
        _health = Math.Clamp(h, 0, 1);
        if (_bound == null) return;
        _bound.SetNumber("health", _health);
        // The colour is the game's choice too: red when low.
        _bound.SetColor("tint", _health < 0.35f ? new Rgba(0.92f, 0.3f, 0.32f) : new Rgba(0.35f, 0.82f, 0.43f));
    }

    public void Load()
    {
        Fetch("anim2d/hud.pages.json", b => _pagesJson = b);
        Fetch("anim2d/hud.png", b => _png = b);
        Fetch("anim2d/hud.rigb", b => _rig = b);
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
            _hud = new SkeletonInstance(_data);
            _menu = new StateMachineInstance(_hud, _data.StateMachines.Find(m => m.Name == "menu") ?? throw new InvalidOperationException("no 'menu' state machine"));
            _bound = new DataInstance(_hud, _data.DataModels.Find(m => m.Name == "hud") ?? throw new InvalidOperationException("no 'hud' data model"), new[] { _menu });
            _menu.Bound = _bound;
            _bound.Observe("choice", OnChoice);
            SetHealth(_health);
        }
        catch (Exception e) { _error = "Could not read the HUD: " + e.Message; }
    }

    void OnChoice(string _)
    {
        int i = (int)MathF.Round(_bound!.GetNumber("choice"));
        _chosen = i >= 0 && i < Choices.Length ? Choices[i] : "?";
    }

    public void Update(float dt)
    {
        if (_menu == null) return;
        _menu.Update(dt);
        foreach (var e in _menu.Events) if (e == "choose") _taps++;
    }

    public void Pointer(float x, float y, bool press) => _menu?.Pointer(0, x, y, press ? PointerPhase.Down : PointerPhase.Move);
    public void PointerUp(float x, float y) => _menu?.Pointer(0, x, y, PointerPhase.Up);

    static readonly float[] QuadUv = new float[8];
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_hud == null) return;
        // The painting is 640 x 360 units; fitted with a margin.
        float scale = MathF.Min(w * 0.92f / 640f, h * 0.92f / 360f);
        _hud.X = x + w * 0.5f; _hud.Y = y + h * 0.5f - 180 * scale;
        _hud.ScaleX = scale; _hud.ScaleY = scale;
        _hud.UpdateWorldTransform();
        renderer.Begin(viewProj);
        Span<float> bg = stackalloc float[] { x, y, x + w, y, x + w, y + h, x, y + h };
        renderer.Batch.AddTriangles(null, BlendState.Normal, bg, QuadUv, QuadIx, new Rgba(0.33f, 0.45f, 0.36f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_hud);
        renderer.End();
    }
}
