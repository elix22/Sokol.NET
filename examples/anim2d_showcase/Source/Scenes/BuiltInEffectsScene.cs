using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;


/// <summary>
/// Scene 19 (plan M12): the effects built into Anim2D, on the walking hero - plain triangles, no textures, no particles:
/// a beam from the front hand that waves with the arm, lightning from the back hand that strikes a new bolt 12 times a
/// second, and a trail behind the front foot. Each is an attachment in a slot of its own (additive light).
/// </summary>
sealed class BuiltInEffectsScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _s;
    readonly EffectAttachment _beam = new("beam", EffectKind.Beam), _bolt = new("bolt", EffectKind.Lightning), _trail = new("trail", EffectKind.Trail);
    bool _beamOn = true, _boltOn = true, _trailOn = true, _walking = true, _glowOn = true, _prepared;

    public bool Ready => _s != null;
    public string Status => _error ?? (Ready
        ? $"beam {(_beamOn ? "on" : "off")} · lightning {(_boltOn ? "on" : "off")} · trail {(_trailOn ? "on" : "off")} · glow {(_glowOn ? "on" : "off")} · {(_walking ? "walking" : "idle")}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Beam", () => { _beamOn = !_beamOn; Show(); }),
        ("Lightning", () => { _boltOn = !_boltOn; Show(); }),
        ("Trail", () => { _trailOn = !_trailOn; Show(); }),
        ("Glow", () => { _glowOn = !_glowOn; SetGlow(); }),
        ("Walk", () => { _walking = !_walking; Walk(); }),
    };

    public void Load()
    {
        Fetch("anim2d/hero.pages.json", b => _pagesJson = b);
        Fetch("anim2d/hero.png", b => _png = b);
        Fetch("anim2d/hero.rigb", b => _rig = b);
    }

    void Fetch(string path, Action<byte[]> done) => SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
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
            // a beam: orange, waving gently, flickering
            _beam.X = 50;
            _beam.Set("length", 260); _beam.Set("width", 26); _beam.Set("wave", 6); _beam.Set("waveLength", 90);
            // lightning: a pale blue bolt reaching ahead of the back hand, two branches
            _bolt.X = 45; _bolt.Rotation = -20;
            _bolt.Set("length", 150); _bolt.Set("strikes", 12); _bolt.Set("branches", 3);
            // a trail behind the front foot: cyan, fading to clear
            _trail.X = 55;
            _trail.Set("time", 0.5f); _trail.Set("widthStart", 30); _trail.Set("widthEnd", 6);
            _trail.SetColor("colorStart", new Rgba(0.55f, 1f, 1f, 1f)); _trail.SetColor("colorEnd", new Rgba(0.2f, 0.4f, 1f, 0f));
            Add("beam", "arm-front-lower", _beam);
            Add("bolt", "arm-back-lower", _bolt);
            Add("trail", "leg-front-lower", _trail);
            _s = new SkeletonInstance(_data);
            _s.SetSkin("blue");
            _s.SetSlotsToSetupPose();
            SetGlow();
            Walk();
            _s.Tracks.Play(1, _data, "wave", loop: true);
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    // a slot of its own for the effect, on the bone, shown with every skin, light added to what is behind it
    void Add(string slotName, string bone, EffectAttachment fx)
    {
        var slot = new SlotData(_data!.Slots.Count, slotName, _data.FindBone(bone)!) { AttachmentName = fx.Name, Blend = SlotBlend.Additive };
        _data.Slots.Add(slot);
        foreach (var skin in _data.Skins) skin.Set(slot.Index, fx.Name, fx);
    }

    void Show()
    {
        if (_s == null) return;
        foreach (var slot in _s.Slots)
            slot.Attachment = slot.Data.Name switch
            {
                "beam" => _beamOn ? _beam : null,
                "bolt" => _boltOn ? _bolt : null,
                "trail" => _trailOn ? _trail : null,
                _ => slot.Attachment,
            };
    }

    // the slots' glow: their light blurred round them (drawn by the renderer's Prepare)
    void SetGlow()
    {
        foreach (var slot in _data!.Slots)
            switch (slot.Name)
            {
                case "beam": slot.Glow = _glowOn ? 0.9f : 0; slot.GlowRadius = 22; break;
                case "bolt": slot.Glow = _glowOn ? 1.4f : 0; slot.GlowRadius = 16; break;
                case "trail": slot.Glow = _glowOn ? 0.8f : 0; slot.GlowRadius = 12; break;
            }
    }

    void Walk() { if (_s != null) _s.Tracks.Play(0, _data!, _walking ? "walk" : "idle", loop: true).MixDuration = 0.3f; }

    public void Update(float dt) => _s?.Update(dt);

    // drawn before the frame's pass: the renderer makes the glows in its own canvas (Prepare), End puts it on screen
    public void Prepare(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h, float pixelsW, float pixelsH)
    {
        if (_s == null) return;
        float scale = MathF.Min(h * 0.8f / 300f, w * 0.5f / 260f);
        _s.X = x + w * 0.35f;
        _s.Y = y + h * 0.1f;
        _s.ScaleX = _s.ScaleY = scale;
        _s.UpdateWorldTransform();
        renderer.Begin(viewProj, pixelsW, pixelsH);
        renderer.Draw(_s);
        renderer.Prepare();
        _prepared = true;
    }

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (!_prepared) return;
        _prepared = false;
        renderer.End();
    }
}
