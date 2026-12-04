using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 6: the robot driven only by data values through the state machine made in the GameEditor (art/
/// author_robot_machine.py): "speed" blends idle and walk, the "hit" trigger plays a hit once, "wave" waves on a layer
/// above. The game sets the values; it never chooses an animation.
/// </summary>
sealed class StateMachineScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _robot;
    StateMachineInstance? _machine;
    float _speedTarget, _speed;
    bool _wave;
    int _steps, _ouches;

    public bool Ready => _machine != null;
    public string Status => _error ?? (Ready
        ? $"speed {_speed:0.0} · move: {_machine!.CurrentState(0)} · wave: {(_machine.CurrentState(1) == "Waving" ? "on" : "off")} · steps {_steps} · hits {_ouches}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Slower", () => _speedTarget = MathF.Max(0, _speedTarget - 0.5f)),
        ("Faster", () => _speedTarget = MathF.Min(1, _speedTarget + 0.5f)),
        ("Wave", () => { _wave = !_wave; _machine?.SetBoolean("wave", _wave); }),
        ("Hit", () => _machine?.Fire("hit")),
    };

    public void Load()
    {
        Fetch("anim2d/hero.pages.json", b => _pagesJson = b);
        Fetch("anim2d/hero.png", b => _png = b);
        Fetch("anim2d/hero.rigb", b => _rig = b);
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
            _robot = new SkeletonInstance(_data);
            _robot.SetSkin("orange");
            _robot.SetSlotsToSetupPose();
            var machine = _data.StateMachines.Find(m => m.Name == "robot") ?? throw new InvalidOperationException("the file has no 'robot' state machine");
            _machine = new StateMachineInstance(_robot, machine);
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    public void Update(float dt)
    {
        if (_machine == null) return;
        // The value eases to where the buttons (or a drag) put it; the machine blends from the value alone.
        _speed += (_speedTarget - _speed) * MathF.Min(1, dt * 4);
        _machine.SetNumber("speed", _speed);
        _machine.Update(dt);
        foreach (var e in _machine.Events)
        {
            if (e == "step") _steps++;
            else if (e == "ouch") _ouches++;
        }
    }

    float _areaW = 1;

    public void Pointer(float x, float y, bool press)
    {
        // Dragging across the stage sets the speed: left stands, right walks.
        if (press || _dragging) _speedTarget = Math.Clamp(x / MathF.Max(_areaW, 1), 0, 1);
        _dragging = press;
    }
    bool _dragging;

    static readonly float[] QuadUv = new float[8];
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_robot == null) return;
        _areaW = w;
        float scale = MathF.Min(h * 0.7f / 320f, w * 0.6f / 300f);
        float ground = y + h * 0.15f;
        _robot.X = x + w * 0.5f; _robot.Y = ground;
        _robot.ScaleX = scale; _robot.ScaleY = scale;
        _robot.UpdateWorldTransform();
        renderer.Begin(viewProj);
        Span<float> floor = stackalloc float[] { x, y, x + w, y, x + w, ground, x, ground };
        renderer.Batch.AddTriangles(null, BlendState.Normal, floor, QuadUv, QuadIx, new Rgba(0.42f, 0.46f, 0.58f).Pack(), Rgba.Black.Pack());
        // A speed bar: how fast the value says.
        float bw = w * 0.5f * _speed;
        Span<float> bar = stackalloc float[] { x + w * 0.25f, y + h * 0.05f, x + w * 0.25f + bw, y + h * 0.05f, x + w * 0.25f + bw, y + h * 0.08f, x + w * 0.25f, y + h * 0.08f };
        renderer.Batch.AddTriangles(null, BlendState.Normal, bar, QuadUv, QuadIx, new Rgba(0.98f, 0.7f, 0.3f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_robot);
        renderer.End();
    }
}
