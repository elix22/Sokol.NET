using System;
using System.Collections.Generic;
using Anim2D;
using Xunit;

namespace SokolAnim2DTests;

// Particle effect attachments (plan M12): files, and the life of a slot's effect against a recording host.
[Collection("ParticleHost")]
public class ParticleTests : IDisposable
{
    sealed class Effect { public string Path = ""; public bool Alive = true; public bool Stopped, StoppedNow; public float X, Y, Rot, Scale, Speed; public Rgba Color; public int Places; }

    sealed class Host : IParticleEffectHost
    {
        public readonly List<Effect> Started = new();
        public object? Start(ParticleEffectAttachment a) { var e = new Effect { Path = a.Effect }; Started.Add(e); return e; }
        public void Place(object effect, float x, float y, float rotation, float scale, Rgba color, float speed)
        {
            var e = (Effect)effect; e.X = x; e.Y = y; e.Rot = rotation; e.Scale = scale; e.Color = color; e.Speed = speed; e.Places++;
        }
        public bool IsAlive(object effect) => ((Effect)effect).Alive;
        public void Stop(object effect, bool immediately) { var e = (Effect)effect; e.Stopped = true; e.StoppedNow = immediately; e.Alive = false; }
    }

    readonly Host _host = new();
    public ParticleTests() { ParticleEffects.Host = _host; }
    public void Dispose() { ParticleEffects.Host = null; }

    static SkeletonData Rig(bool loop = true)
    {
        var d = new SkeletonData();
        var root = new BoneData(0, "root", null);
        var arm = new BoneData(1, "arm", root) { X = 100, Y = 50, Rotation = 90, ScaleX = 2, ScaleY = 2 };
        d.Bones.Add(root); d.Bones.Add(arm);
        d.Slots.Add(new SlotData(0, "body", root) { AttachmentName = "body" });
        d.Slots.Add(new SlotData(1, "spark", arm) { AttachmentName = "spark" });
        var skin = new SkinData("default");
        var body = new RegionAttachment("body") { Width = 10, Height = 10 }; body.UpdateGeometry(); skin.Set(0, "body", body);
        skin.Set(1, "spark", new ParticleEffectAttachment("spark")
        {
            Effect = "effects/Laser01.efkefc", X = 10, Y = 0, Rotation = 30, Scale = 20, Speed = 1.5f, Loop = loop, Color = new Rgba(1, 0.5f, 0.25f, 1),
            ZForward = loop,
        });
        d.Skins.Add(skin); d.DefaultSkin = skin;
        return d;
    }

    static DrawList Draw(SkeletonInstance s) { s.UpdateWorldTransform(); var l = new DrawList(); l.Add(s); return l; }

    [Fact]
    public void Particle_attachment_survives_json_and_binary()
    {
        var d = Rig(loop: false);
        foreach (var back in new[] { RigJson.Read(RigJson.Write(d)), RigBinary.Read(RigBinary.Write(d)) })
        {
            var p = (ParticleEffectAttachment)back.DefaultSkin!.Get(1, "spark")!;
            Assert.Equal("effects/Laser01.efkefc", p.Effect);
            Assert.Equal(10, p.X); Assert.Equal(30, p.Rotation); Assert.Equal(20, p.Scale); Assert.Equal(1.5f, p.Speed);
            Assert.False(p.Loop);
            Assert.False(p.ZForward);
            Assert.Equal(new Rgba(1, 0.5f, 0.25f, 1).ToHex(), p.Color.ToHex());   // colours are stored at 8 bits a channel
        }
    }

    [Fact]
    public void A_shown_effect_starts_once_follows_its_bone_and_draws_in_its_place()
    {
        var s = new SkeletonInstance(Rig());
        var list = Draw(s);
        Assert.Single(_host.Started);
        var e = _host.Started[0];
        // the arm: at (100, 50), turned 90 degrees, scaled 2: the offset (10, 0) lands at (100, 70); scale 20 x 2
        Assert.Equal(100, e.X, 1e-3f); Assert.Equal(70, e.Y, 1e-3f);
        Assert.Equal(120, e.Rot, 1e-3f);
        Assert.Equal(40, e.Scale, 1e-3f);
        Assert.Equal(1.5f, e.Speed);
        // the effect's run comes after the body's triangles: drawn in the slot order, with no vertices of its own
        Assert.Equal(2, list.Runs.Count);
        Assert.Null(list.Runs[0].Effect);
        Assert.Same(e, list.Runs[1].Effect);
        Assert.Equal(0, list.Runs[1].IndexCount);
        Draw(s); Draw(s);
        Assert.Single(_host.Started);
        Assert.Equal(3, e.Places);
    }

    [Fact]
    public void A_looping_effect_plays_again_when_it_ends_a_single_one_does_not()
    {
        var looping = new SkeletonInstance(Rig(loop: true));
        Draw(looping);
        _host.Started[0].Alive = false;
        Draw(looping);
        Assert.Equal(2, _host.Started.Count);

        _host.Started.Clear();
        var once = new SkeletonInstance(Rig(loop: false));
        Draw(once);
        _host.Started[0].Alive = false;
        Draw(once); Draw(once);
        Assert.Single(_host.Started);
    }

    [Fact]
    public void The_effect_stops_when_the_slot_stops_showing_it_and_starts_again_when_shown()
    {
        var s = new SkeletonInstance(Rig(loop: false));
        Draw(s);
        var first = _host.Started[0];
        var spark = s.Slots[1].Attachment;
        s.Slots[1].Attachment = null;
        Draw(s);
        Assert.True(first.Stopped);
        Assert.False(first.StoppedNow);       // what was emitted plays out
        s.Slots[1].Attachment = spark;
        Draw(s);
        Assert.Equal(2, _host.Started.Count);  // shown again: a single effect plays again
        s.StopParticleEffects();
        Assert.True(_host.Started[1].Stopped && _host.Started[1].StoppedNow);
    }

    [Fact]
    public void A_hidden_bone_stops_its_effect_and_no_host_draws_nothing()
    {
        var s = new SkeletonInstance(Rig());
        Draw(s);
        s.Bones[1].Active = false;
        Draw(s);
        Assert.True(_host.Started[0].Stopped);

        ParticleEffects.Host = null;
        var list = Draw(new SkeletonInstance(Rig()));
        Assert.Single(list.Runs);              // the body only
    }
}

[CollectionDefinition("ParticleHost", DisableParallelization = true)]
public class ParticleHostCollection { }
