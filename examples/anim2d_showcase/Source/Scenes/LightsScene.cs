using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;


/// <summary>
/// Scene 20 (plan M12): 2D lights. The walking hero in a dark room (a wall and a floor, vector shapes): a warm torch in the
/// front hand that swings with the arm, a cool spot above the head that looks down ahead, a dim blue ambient.
/// The hero, the wall and the floor are lit slots; the torch's flame is not (it is the light).
/// </summary>
sealed class LightsScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _s;
    LightData? _torch, _spot;
    bool _torchOn = true, _spotOn = true, _walking = true, _glowOn = true;
    static readonly Rgba Ambient = new(0.16f, 0.18f, 0.26f, 1f);

    public bool Ready => _s != null;
    public string Status => _error ?? (Ready
        ? $"torch {(_torchOn ? "on" : "off")} · spot {(_spotOn ? "on" : "off")} · flame glow {(_glowOn ? "on" : "off")} · {(_walking ? "walking" : "idle")} · {_lights} lights"
        : "Loading…");
    int _lights;

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Torch", () => { _torchOn = !_torchOn; SetLights(); }),
        ("Spot", () => { _spotOn = !_spotOn; SetLights(); }),
        ("Glow", () => { _glowOn = !_glowOn; foreach (var sl in _data!.Slots) if (sl.Name == "flame") sl.Glow = _glowOn ? 1f : 0f; }),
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
            var root = _data.Bones[0];
            // every slot of the hero is lit
            foreach (var slot in _data.Slots) slot.Lit = true;
            // a wall and a floor behind it, lit too, drawn first
            Backdrop("wall", root, 0, 230, 1400, 460, new Rgba(0.62f, 0.6f, 0.56f, 1f));
            Backdrop("floor", root, 0, -40, 1400, 80, new Rgba(0.45f, 0.38f, 0.3f, 1f));
            // the torch: a warm point light at the front hand, with a small flame (not lit: it is the light)
            var hand = _data.FindBone("arm-front-lower")!;
            _torch = new LightData("torch", hand) { X = 55, Color = new Rgba(1f, 0.62f, 0.3f, 1f), Intensity = 1.8f, Radius = 420, Height = 70, Falloff = 1.4f };
            var flame = new ShapeAttachment("flame") { Kind = ShapeKind.Ellipse, Width = 18, Height = 26, X = 55 };
            flame.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(1f, 0.75f, 0.3f, 1f)) });
            var flameSlot = new SlotData(_data.Slots.Count, "flame", hand) { AttachmentName = "flame", Blend = SlotBlend.Additive, Glow = 1f, GlowRadius = 18 };
            _data.Slots.Add(flameSlot);
            foreach (var skin in _data.Skins) skin.Set(flameSlot.Index, "flame", flame);
            // the spot: cool light from the antenna, looking down ahead of the hero
            // (on the root: a lamp above the hero's head, moving with it)
            _spot = new LightData("spot", root) { Kind = LightKind.Spot, X = 30, Y = 360, Rotation = -55, Cone = 28, Softness = 0.6f,
                                                  Color = new Rgba(0.55f, 0.75f, 1f, 1f), Intensity = 1.4f, Radius = 650, Height = 160, Falloff = 1.1f };
            _data.Ambient = Ambient;
            SetLights();
            _s = new SkeletonInstance(_data);
            _s.SetSkin("blue");
            _s.SetSlotsToSetupPose();
            // the wall and the floor first in the draw order
            for (int k = 0; k < 2; k++)
            {
                int from = Array.FindIndex(_s.DrawOrder, x => x.Data.Name == (k == 0 ? "wall" : "floor"));
                var moving = _s.DrawOrder[from];
                Array.Copy(_s.DrawOrder, k, _s.DrawOrder, k + 1, from - k);
                _s.DrawOrder[k] = moving;
            }
            Walk();
            _s.Tracks.Play(1, _data, "wave", loop: true);
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    void Backdrop(string name, BoneData bone, float x, float y, float w, float h, Rgba color)
    {
        var shape = new ShapeAttachment(name) { Kind = ShapeKind.Rectangle, Width = w, Height = h, X = x, Y = y };
        shape.Fills.Add(new ShapeFill { Paint = Paint.Solid(color) });
        var slot = new SlotData(_data!.Slots.Count, name, bone) { AttachmentName = name, Lit = true };
        _data.Slots.Add(slot);
        foreach (var skin in _data.Skins) skin.Set(slot.Index, name, shape);
    }

    void SetLights()
    {
        if (_data == null) return;
        _data.Lights.Clear();
        if (_torchOn) _data.Lights.Add(_torch!);
        if (_spotOn) _data.Lights.Add(_spot!);
        _lights = _data.Lights.Count;
        if (_s != null)
            foreach (var slot in _s.Slots) if (slot.Data.Name == "flame") slot.Attachment = _torchOn ? _s.Data.Skins[0].Get(slot.Data.Index, "flame") : null;
    }

    void Walk() { if (_s != null) _s.Tracks.Play(0, _data!, _walking ? "walk" : "idle", loop: true).MixDuration = 0.3f; }

    public void Update(float dt) => _s?.Update(dt);

    // prepared before the pass (the flame glows); End puts the canvas on screen
    bool _prepared;

    public void Prepare(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h, float pixelsW, float pixelsH)
    {
        if (_s == null) return;
        float scale = MathF.Min(h * 0.8f / 340f, w * 0.9f / 1000f);
        _s.X = x + w * 0.4f;
        _s.Y = y + h * 0.12f;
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
