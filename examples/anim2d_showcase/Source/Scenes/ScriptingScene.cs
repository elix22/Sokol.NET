using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;
using Showcase;

/// <summary>
/// Scene 17 (plan M11): a scripted part made in the GameEditor - every hook a C# class compiled into the game and
/// registered with one call (no reflection): sparks round a breathing blob (node script, path effect), chips round a ring
/// (layout script), an energy bar on notches (converter), a machine that flashes when charged (condition, action, a keyed
/// script setting) and bobs on a springy curve (curve script). "Charge" adds energy; a tap on the core sets the sparks flying.
/// </summary>
sealed class ScriptingScene : IShowcaseScene
{
    string? _error;
    SkeletonInstance? _s;
    StateMachineInstance? _m;
    DataInstance? _hud;
    float _scale = 1;

    public bool Ready => _s != null;
    public string Status => _error ?? (_m is { } m && _s is { } s
        ? $"energy {m.GetNumber("energy"):0.00} · pulses {m.GetNumber("pulses"):0} · {m.CurrentState(0)} · scripts made {Made(s)} of {s.Data.Scripts.Count - 1} (+1 curve)"
        : "Loading…");

    static int Made(SkeletonInstance s) { int n = 0; foreach (var x in s.ScriptInstances) if (x != null) n++; return n; }

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Charge", () => { if (_m is { } m) m.SetNumber("energy", MathF.Min(1, m.GetNumber("energy") + 0.25f)); }),
        ("Tap core", () => { if (_s?.FindBone("core") is { } b) _s.ScriptPointer(b.WorldX + 5, b.WorldY + 5, StateMachineInstance.PointerPhase.Down); }),
        ("Faster sparks", () => { if (_s?.FindScript("sparks") is { } sp) sp.SetNumber(sp.SettingIndex("speed"), sp.Number("speed") >= 4 ? 1 : sp.Number("speed") + 1); }),
    };

    public void Load()
    {
        SFilesystem.LoadFileAsync("anim2d/scripted.rigb", (p, bytes, status) =>
        {
            if (bytes == null) { _error = $"Could not load {p} ({status})"; return; }
            try
            {
                var data = RigBinary.Read(bytes);
                _s = new SkeletonInstance(data);
                _m = new StateMachineInstance(_s, data.StateMachines[0]);
                _hud = new DataInstance(_s, data.DataModels.Find(m => m.Name == "hud")!);
            }
            catch (Exception e) { _error = "Could not read the scripted part: " + e.Message; }
        });
    }

    public void Update(float dt)
    {
        if (_s == null) return;
        _m!.Update(dt);
        // the game's glue: the bar shows the machine's energy (through the converter script)
        _hud!.SetNumber("energy", _m.GetNumber("energy"));
        _hud.Apply(dt);
        _s.Animate(dt);
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_s == null) return;
        // the part is about 360 x 460 units: shrunk (never grown) to fit, centred
        _scale = MathF.Min(1.4f, MathF.Min(w / 380, h / 480));
        _s.ScaleX = _s.ScaleY = _scale;
        _s.X = x + w / 2;
        _s.Y = y + h / 2 - 10 * _scale;
        _s.UpdateWorldTransform();
        renderer.Begin(viewProj);
        renderer.Draw(_s);
        renderer.End();
    }

    public void Pointer(float x, float y, bool press)
    {
        if (press && _m != null) _m.Pointer(0, x, y, StateMachineInstance.PointerPhase.Down);
    }
}
