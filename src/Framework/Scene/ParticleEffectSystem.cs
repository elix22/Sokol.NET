using System;
using System.Collections.Generic;
using System.Numerics;
using Frent;
using GameEditor.Framework.ECS;
using GameEditor.Framework.ECS.Components;
using Sokol.Effects;

namespace GameEditor.Framework.Scene
{
    /// <summary>
    /// Plays the <see cref="ParticleEffect"/>s of the world in Effekseer and draws Effekseer's effects into the scene's
    /// views (plan M12). Once a frame, at the first view drawn, each effect is started (Play On Start, or a script's
    /// <see cref="Play"/>), started again when it ends and loops, moved to its entity, and stopped when its entity or
    /// component goes. In an editor the scene's effects play while it is edited, so the views show them.
    /// Effects a script plays itself (<see cref="EffekseerEffect.Play(Vector3)"/>) are drawn too; those on 2D bones are
    /// drawn by their skeletons (layers 29 and 30).
    /// </summary>
    public static class ParticleEffectSystem
    {
        enum State : byte { Waiting, Playing, Done, Stopped }

        sealed class Playing
        {
            public EffekseerEffect? Effect;
            public string Path = "";
            public EffekseerHandle Handle = EffekseerHandle.Invalid;
            public State State;
            public bool Requested;      // Play() called: start even without Play On Start
            public ulong Seen;
        }

        static readonly Dictionary<Entity, Playing> s_playing = new();
        static readonly Dictionary<string, EffekseerEffect> s_effects = new(StringComparer.OrdinalIgnoreCase);
        static readonly List<Entity> s_gone = new();
        static EffekseerRenderer? s_renderer;
        static ulong s_synced = ulong.MaxValue;

        /// <summary>Starts the entity's effect (again, from its beginning).</summary>
        public static void Play(Entity e)
        {
            var p = Get(e);
            p.Handle.Stop();
            p.Handle = EffekseerHandle.Invalid;
            p.Requested = true;
            p.State = State.Waiting;
        }

        /// <summary>Stops the entity's effect (its particles go at once); it stays stopped until <see cref="Play"/>.</summary>
        public static void Stop(Entity e)
        {
            var p = Get(e);
            p.Handle.Stop();
            p.Handle = EffekseerHandle.Invalid;
            p.State = State.Stopped;
        }

        /// <summary>The entity's playing effect (invalid when it is not playing): its dynamic inputs, triggers, pause.</summary>
        public static EffekseerHandle HandleOf(Entity e) => s_playing.TryGetValue(e, out var p) ? p.Handle : EffekseerHandle.Invalid;

        /// <summary>Whether the entity's effect is playing.</summary>
        public static bool IsPlaying(Entity e) => s_playing.TryGetValue(e, out var p) && p.Handle.Exists;

        static Playing Get(Entity e)
        {
            if (!s_playing.TryGetValue(e, out var p)) s_playing[e] = p = new Playing();
            return p;
        }

        /// <summary>
        /// Draws the effects into the pass that is open (a view of the world, after its sprites). <paramref name="offscreen"/>:
        /// an RGBA8 target with depth, as the sprites; else the swapchain.
        /// </summary>
        public static void Draw(ECSWorld world, in Matrix4x4 viewProj, bool offscreen)
        {
            ulong frame = Sokol.SApp.sapp_frame_count();
            if (frame != s_synced) { s_synced = frame; Sync(world, frame); }
            if (!EffekseerSystem.IsRunning) return;
            if (!Camera(in viewProj, out var view, out var projection)) return;
            s_renderer ??= new EffekseerRenderer();
            s_renderer.Format = offscreen
                ? new EffekseerPassFormat { Color = Sokol.SG.sg_pixel_format.SG_PIXELFORMAT_RGBA8, Depth = Sokol.SG.sg_pixel_format.SG_PIXELFORMAT_DEPTH, Samples = 1 }
                : EffekseerPassFormat.Swapchain;
            s_renderer.Draw(in view, in projection);
        }

        static void Sync(ECSWorld world, ulong frame)
        {
            if (world.HasAnyComponent<ParticleEffect>() && EffekseerSystem.EnsureRunning())
                foreach (var row in world.Query<ActiveFlag, ParticleEffect, Transform>()
                                         .EnumerateWithEntities<ActiveFlag, ParticleEffect, Transform>())
                {
                    if (!row.Item1.Value.Active) continue;
                    ref readonly ParticleEffect c = ref row.Item2.Value;
                    string path = c.Effect ?? "";
                    if (path.Length == 0) continue;
                    var p = Get(row.Entity);
                    p.Seen = frame;
                    if (p.Path != path)
                    {
                        p.Handle.Stop();
                        p.Handle = EffekseerHandle.Invalid;
                        p.Path = path;
                        if (!s_effects.TryGetValue(path, out p.Effect)) s_effects[path] = p.Effect = EffekseerEffect.Load(path);
                        if (p.State != State.Stopped) p.State = State.Waiting;
                    }
                    Matrix4x4 model = Transform.GetWorldMatrix(world, row.Item3.Value);
                    if (!Matrix4x4.Decompose(model, out var scale, out var rotation, out var position))
                    { scale = Vector3.One; rotation = Quaternion.Identity; position = model.Translation; }
                    scale *= c.Scale;

                    bool alive = p.Handle.Exists;
                    if (!alive && p.State == State.Playing) p.State = c.Loop ? State.Waiting : State.Done;
                    if (!alive && p.State == State.Waiting && (c.PlayOnStart || p.Requested) && p.Effect is { IsReady: true } effect)
                    {
                        p.Handle = effect.Play(position, rotation, scale, c.Speed);
                        if (p.Handle.IsValid) { p.State = State.Playing; alive = true; }
                    }
                    if (!alive) continue;
                    var h = p.Handle;
                    h.SetLocation(position);
                    h.SetRotation(rotation);
                    h.SetScale(scale);
                    h.Speed = c.Speed;
                    h.SetColor(c.Color);
                    h.Shown = c.Visible;
                }
            // the entity, its component or its effect went (or it was made inactive): its effect stops
            s_gone.Clear();
            foreach (var kv in s_playing) if (kv.Value.Seen != frame) s_gone.Add(kv.Key);
            foreach (var e in s_gone) { s_playing[e].Handle.Stop(); s_playing.Remove(e); }
        }

        /// <summary>
        /// The camera of a view from its view-projection (the views give only that): its eye, forward and up from the
        /// inverse, and the projection that, after that view, gives the same matrix. Effekseer turns billboards to it.
        /// </summary>
        public static bool Camera(in Matrix4x4 viewProj, out Matrix4x4 view, out Matrix4x4 projection)
        {
            view = projection = Matrix4x4.Identity;
            if (!Matrix4x4.Invert(viewProj, out var inv)) return false;
            Vector3 At(float x, float y, float z) { var v = Vector4.Transform(new Vector4(x, y, z, 1f), inv); return new Vector3(v.X, v.Y, v.Z) / v.W; }
            Vector3 near = At(0, 0, 0.1f), far = At(0, 0, 0.9f), mid = At(0, 0, 0.5f);
            Vector3 forward = far - near, up = At(0, 0.5f, 0.5f) - mid;
            if (forward.LengthSquared() < 1e-12f || up.LengthSquared() < 1e-12f) return false;
            forward = Vector3.Normalize(forward);
            up = Vector3.Normalize(up - Vector3.Dot(up, forward) * forward);
            // a perspective camera's eye: the point its projection sends to w = 0; an orthographic one has none (any point on its axis)
            var eye4 = Vector4.Transform(new Vector4(0, 0, 1, 0), inv);
            Vector3 eye = MathF.Abs(eye4.W) > 1e-7f ? new Vector3(eye4.X, eye4.Y, eye4.Z) / eye4.W : At(0, 0, 0f) - forward;
            view = Matrix4x4.CreateLookAt(eye, eye + forward, up);
            if (!Matrix4x4.Invert(view, out var invView)) return false;
            projection = invView * viewProj;
            return true;
        }
    }
}
