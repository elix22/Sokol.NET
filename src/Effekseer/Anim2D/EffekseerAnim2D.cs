using System;
using System.Collections.Generic;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using static Sokol.Effekseer;

namespace Sokol.Effects
{
    /// <summary>
    /// Effekseer as the particle player of Anim2D (plan M12): plays the effects of
    /// <see cref="ParticleEffectAttachment"/> slots and draws each one in its slot's place in the skeleton's draw order.
    /// Call <see cref="Install"/> once (Effekseer itself starts with the first effect); keep calling
    /// <see cref="EffekseerSystem.Update"/> each frame. A game that does not use Anim2D leaves this folder (src/Effekseer/Anim2D)
    /// out of its sources.
    /// <para>
    /// Anim2D's effects live on Effekseer layer <see cref="Layer"/>, which 3D <see cref="EffekseerRenderer"/>s leave out. To
    /// draw one in its place it is moved to layer <see cref="DrawLayer"/>, drawn by a renderer that shows only that layer,
    /// then moved back. The camera looks down -Z from far away, so billboards face the screen.
    /// </para>
    /// </summary>
    public sealed class EffekseerAnim2D : IParticleEffectHost, IParticleEffectDrawer
    {
        public const int Layer = 29, DrawLayer = 30;
        const float CameraDistance = 1000f;

        static EffekseerAnim2D? s_instance;

        public static void Install()
        {
            s_instance ??= new EffekseerAnim2D();
            ParticleEffects.Host = s_instance;
            SkeletonRenderer.ParticleDrawer = s_instance;
        }

        public static void Uninstall()
        {
            if (ParticleEffects.Host == s_instance) ParticleEffects.Host = null;
            if (SkeletonRenderer.ParticleDrawer == s_instance) SkeletonRenderer.ParticleDrawer = null;
            s_instance?._renderer.Dispose();
            s_instance = null;
        }

        sealed class Playing
        {
            public EffekseerEffect Effect = null!;
            public EffekseerHandle Handle = EffekseerHandle.Invalid;
            public bool Stopped;
            public int SincePlay;
            public float Speed = 1;
            public bool ZForward;
        }

        readonly Dictionary<string, EffekseerEffect> _effects = new(StringComparer.OrdinalIgnoreCase);
        readonly Stack<Playing> _free = new();
        readonly EffekseerRenderer _renderer = new() { CullingMask = 1 << DrawLayer };
        static readonly Matrix4x4 s_view = Matrix4x4.CreateTranslation(0, 0, -CameraDistance);
        static readonly Matrix4x4 s_unview = Matrix4x4.CreateTranslation(0, 0, CameraDistance);
        static readonly Quaternion QuarterY = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);

        EffekseerAnim2D() { }

        public object? Start(ParticleEffectAttachment attachment)
        {
            if (!EffekseerSystem.EnsureRunning()) return null;
            if (!_effects.TryGetValue(attachment.Effect, out var effect))
                _effects[attachment.Effect] = effect = EffekseerEffect.Load(attachment.Effect);
            if (effect.State == EffekseerLoadState.Failed) return null;
            // ended ones are used again: a looping effect restarts without garbage
            var p = _free.Count > 0 ? _free.Pop() : new Playing();
            p.Effect = effect; p.ZForward = attachment.ZForward;
            p.Handle = EffekseerHandle.Invalid; p.Stopped = false; p.SincePlay = 0; p.Speed = 1;
            return p;
        }

        public void Place(object effect, float x, float y, float rotation, float scale, Rgba color, float speed)
        {
            var p = (Playing)effect;
            if (p.Stopped) return;
            if (!p.Handle.IsValid)
            {
                if (!p.Effect.IsReady) return;                    // its files are still loading: it starts once they are in
                p.Handle = p.Effect.Play(new Vector3(x, y, 0));
                p.Handle.SetLayer(Layer);
                p.SincePlay = 0;
            }
            else p.SincePlay++;
            p.Handle.SetLocation(new Vector3(x, y, 0));
            // the bone's turn in the screen's plane; a ZForward effect is first turned a quarter about Y (+Z to +X, Y up)
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rotation * (MathF.PI / 180f));
            if (p.ZForward) q = Quaternion.Concatenate(QuarterY, q);
            float w = Math.Clamp(q.W, -1f, 1f), sin = MathF.Sqrt(1 - w * w);
            if (sin < 1e-5f) p.Handle.SetRotation(Vector3.UnitZ, 0);
            else p.Handle.SetRotation(new Vector3(q.X, q.Y, q.Z) / sin, 2 * MathF.Acos(w));
            p.Handle.SetScale(new Vector3(scale, scale, scale));
            p.Handle.SetColor(new Vector4(color.R, color.G, color.B, color.A));
            if (speed != p.Speed) { p.Handle.Speed = speed; p.Speed = speed; }
        }

        public bool IsAlive(object effect)
        {
            var p = (Playing)effect;
            if (p.Stopped) return false;
            if (!p.Handle.IsValid) return p.Effect.State != EffekseerLoadState.Failed;   // still loading
            // a play takes effect when the effects are next drawn: count it alive for its first frames
            if (p.SincePlay < 3 || p.Handle.Exists) return true;
            p.Stopped = true;
            _free.Push(p);                                       // Anim2D drops it now (and starts another if it loops)
            return false;
        }

        public void Stop(object effect, bool immediately)
        {
            var p = (Playing)effect;
            if (p.Stopped) return;
            p.Stopped = true;
            if (p.Handle.IsValid) { if (immediately) p.Handle.Stop(); else p.Handle.StopRoot(); }
            _free.Push(p);
        }

        public void Draw(object effect, in Matrix4x4 viewProjection, in PassFormat format)
        {
            var p = (Playing)effect;
            if (!p.Handle.IsValid || p.Stopped) return;
            p.Handle.SetLayer(DrawLayer);
            _renderer.Format = new EffekseerPassFormat { Color = format.Color, Depth = format.Depth, Samples = Math.Max(1, format.Samples) };
            // view x projection = the skeleton's own view-projection; the camera itself sits back on +Z
            _renderer.Draw(s_view, s_unview * viewProjection);
            p.Handle.SetLayer(Layer);
        }
    }
}
