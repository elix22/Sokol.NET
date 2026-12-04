using System;

namespace Anim2D
{
    /// <summary>
    /// A particle effect shown by a slot (plan M12): an effect made in the Effekseer editor (.efkefc), played at the slot's
    /// bone (offset by X, Y, turned by Rotation, sized by Scale: world units per effect unit) while the slot shows this
    /// attachment, and drawn in the slot's place in the draw order. Anim2D itself plays nothing: a game installs a player
    /// in <see cref="ParticleEffects.Host"/> (src/Effekseer: <c>EffekseerAnim2D.Install()</c>); without one the slot shows
    /// nothing.
    /// </summary>
    public sealed class ParticleEffectAttachment : Attachment
    {
        /// <summary>The effect file, as the game reads it (relative to its assets).</summary>
        public string Effect = "";
        public float X, Y, Rotation;
        /// <summary>World units per effect unit (effects are made in metres; 2D rigs are in pixels).</summary>
        public float Scale = 40;
        /// <summary>Playback speed (1 = as made).</summary>
        public float Speed = 1;
        /// <summary>Played again when it ends (else once each time the slot starts showing it).</summary>
        public bool Loop = true;
        /// <summary>Multiplies the effect's colours (and the slot's colour does too).</summary>
        public Rgba Color = Rgba.White;
        /// <summary>
        /// Effects are made in 3D with Y up, firing along +Z (into a 2D screen). On: the effect's +Z is turned to point along
        /// the bone (in the screen's plane), Y stays up. Off: shown as made (its XY plane faces the screen).
        /// </summary>
        public bool ZForward = true;

        public ParticleEffectAttachment(string name) : base(name) { }
    }

    /// <summary>Plays the effects of <see cref="ParticleEffectAttachment"/>s (implemented by an effects runtime).</summary>
    public interface IParticleEffectHost
    {
        /// <summary>Starts the attachment's effect (as set: file, loop, <see cref="ParticleEffectAttachment.ZForward"/>); returns the
        /// playing effect, or null if it cannot play.</summary>
        object? Start(ParticleEffectAttachment attachment);
        /// <summary>Moves a playing effect: world position, rotation (degrees, counterclockwise), uniform scale, tint, speed.</summary>
        void Place(object effect, float x, float y, float rotation, float scale, Rgba color, float speed);
        /// <summary>False once it has ended (all its particles gone).</summary>
        bool IsAlive(object effect);
        /// <summary>Stops it: at once, or by letting what was emitted play out.</summary>
        void Stop(object effect, bool immediately);
    }

    /// <summary>Where Anim2D finds the effects player.</summary>
    public static class ParticleEffects
    {
        public static IParticleEffectHost? Host { get; set; }
    }

    public sealed partial class SkeletonSlot
    {
        /// <summary>The effect this slot is playing for <see cref="ParticleAttachment"/> (the host's object), if any.</summary>
        internal object? ParticleEffect;
        internal ParticleEffectAttachment? ParticleAttachment;
        /// <summary>Started once (a non-looping effect is not started again while the slot keeps showing it).</summary>
        internal bool ParticleStarted;

        /// <summary>Stops this slot's effect (the slot stopped showing it, or the skeleton is going away).</summary>
        internal void StopParticles(bool immediately)
        {
            if (ParticleEffect != null) ParticleEffects.Host?.Stop(ParticleEffect, immediately);
            ParticleEffect = null; ParticleAttachment = null; ParticleStarted = false;
        }
    }

    public sealed partial class SkeletonInstance
    {
        /// <summary>Stops every particle effect this skeleton's slots are playing (call when the skeleton goes away).</summary>
        public void StopParticleEffects(bool immediately = true)
        {
            var slots = Slots.AsSpan();
            for (int i = 0; i < slots.Length; i++) if (slots[i].ParticleEffect != null) slots[i].StopParticles(immediately);
        }
    }

    public sealed partial class DrawList
    {
        /// <summary>A slot showing a particle effect: (re)started as needed, moved to its bone, and drawn in its place.</summary>
        void AddParticles(SkeletonInstance skeleton, SkeletonSlot slot, ParticleEffectAttachment pe)
        {
            var host = ParticleEffects.Host;
            if (host == null || pe.Effect.Length == 0) return;
            if (slot.ParticleEffect != null && !host.IsAlive(slot.ParticleEffect))
                slot.ParticleEffect = null;                       // it ended: played again below when it loops
            if (slot.ParticleEffect == null && (pe.Loop || !slot.ParticleStarted))
            {
                slot.ParticleEffect = host.Start(pe);
                slot.ParticleAttachment = pe;
                if (slot.ParticleEffect != null) slot.ParticleStarted = true;
            }
            slot.ParticleAttachment = pe;
            if (slot.ParticleEffect == null) return;
            var b = slot.Bone;
            var p = b.LocalToWorld(new System.Numerics.Vector2(pe.X, pe.Y));
            float rotation = b.LocalToWorldRotation(pe.Rotation);
            float scale = pe.Scale * MathF.Sqrt(MathF.Abs(b.A * b.D - b.B * b.C));
            host.Place(slot.ParticleEffect, p.X, p.Y, rotation, scale, skeleton.Color * slot.Color * pe.Color, pe.Speed);
            _runs.Add(new DrawRun { Effect = slot.ParticleEffect, VertexStart = VertexCount, IndexStart = IndexCount, Layer = _layerMode, LayerKey = _layerKey,
                                    Scissor = _scissorOn, ScissorX0 = _sx0, ScissorY0 = _sy0, ScissorX1 = _sx1, ScissorY1 = _sy1 });
        }
    }
}
