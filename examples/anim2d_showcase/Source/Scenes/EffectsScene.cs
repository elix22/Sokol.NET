using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;


/// <summary>
/// Scene 18 (plan M12): particle effects made in the Effekseer editor on a 2D character. A laser from the front hand
/// follows the arm as it waves and draws in front of the character; a burst on the hip draws behind the body (each effect
/// sits in its slot's place in the draw order). The effects play in Effekseer (src/Effekseer, EffekseerAnim2D).
/// </summary>
sealed class EffectsScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _s;
    ParticleEffectAttachment? _laser;
    bool _walking = true, _waving = true, _laserOn = true;

    public bool Ready => _s != null;
    public string Status => _error ?? (Ready
        ? $"laser {(_laserOn ? "on" : "off")} · {(_walking ? "walking" : "idle")} · {(_waving ? "waving" : "arm down")} · particles free {Sokol.Effects.EffekseerSystem.FreeInstances}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Laser", () => { _laserOn = !_laserOn; SetLaser(); }),
        ("Wave", () => { _waving = !_waving; Wave(); }),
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
            // two effect slots added to the character as a game (or the editor) would: a laser at the front hand, a burst
            // on the hip
            var hand = _data.FindBone("arm-front-lower")!;
            var hip = _data.FindBone("hip")!;
            var laserSlot = new SlotData(_data.Slots.Count, "laser", hand) { AttachmentName = "laser" };
            _data.Slots.Add(laserSlot);
            var burstSlot = new SlotData(_data.Slots.Count, "burst", hip) { AttachmentName = "burst" };
            _data.Slots.Add(burstSlot);
            _laser = new ParticleEffectAttachment("laser")
            {
                Effect = "anim2d/effects/Laser01.efkefc", X = 50, Rotation = 0, Scale = 6,   // the beam is 76 effect units long
            };
            var burst = new ParticleEffectAttachment("burst") { Effect = "anim2d/effects/TriggerLaser.efkefc", Y = 40, Scale = 22 };
            foreach (var skin in _data.Skins) { skin.Set(laserSlot.Index, "laser", _laser); skin.Set(burstSlot.Index, "burst", burst); }
            _s = new SkeletonInstance(_data);
            _s.SetSkin("blue");
            _s.SetSlotsToSetupPose();
            // the burst draws behind everything but the shadow: move it to just after the shadow in the draw order
            int from = Array.FindIndex(_s.DrawOrder, x => x.Data == burstSlot);
            var moving = _s.DrawOrder[from];
            Array.Copy(_s.DrawOrder, 1, _s.DrawOrder, 2, from - 1);
            _s.DrawOrder[1] = moving;
            Walk(); Wave();
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    void Walk() { if (_s != null) _s.Tracks.Play(0, _data!, _walking ? "walk" : "idle", loop: true).MixDuration = 0.3f; }

    void Wave()
    {
        if (_s == null) return;
        if (_waving) _s.Tracks.Play(1, _data!, "wave", loop: true).MixDuration = 0.3f;
        else _s.Tracks.PlayEmpty(1, 0.3f);
    }

    void SetLaser()
    {
        if (_s == null) return;
        var slot = Array.Find(_s.Slots, x => x.Data.Name == "laser")!;
        slot.Attachment = _laserOn ? _laser : null;
    }

    public void Update(float dt) => _s?.Update(dt);

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_s == null) return;
        // the character is about 300 units tall, the laser reaches to its right
        float scale = MathF.Min(h * 0.8f / 300f, w * 0.5f / 260f);
        _s.X = x + w * 0.3f;
        _s.Y = y + h * 0.1f;
        _s.ScaleX = _s.ScaleY = scale;
        _s.UpdateWorldTransform();
        renderer.Begin(viewProj);
        renderer.Draw(_s);
        renderer.End();
    }
}
