using System.Numerics;
using Anim2D;
using GameEditor.Framework.Assets;
using GameEditor.Framework.ECS;
using GameEditor.Framework.ECS.Components;

namespace GameEditor.Framework.Scene
{
    /// <summary>
    /// Plays the <see cref="Skeleton2DRenderer"/>s of the world: makes each character when its file has been read, keeps its skin
    /// and animation to what the component says, and moves it on by the game time passed. Run once a game frame after the
    /// scripts, only while the game plays; the render system makes and poses characters in a scene that is not playing
    /// (the editor shows the animation's first frame). A moved entity tells its character's physics, so hair and cloth
    /// lag behind; a teleport does too, so a script that teleports calls <c>Instance.ResetPhysics()</c> after it.
    /// </summary>
    public static class Skeleton2DSystem
    {
        public static void Update(ECSWorld world, float deltaTime)
        {
            if (!world.HasAnyComponent<Skeleton2DRenderer>()) return;
            foreach (var row in world.Query<ActiveFlag, Skeleton2DRenderer, Transform>()
                                     .EnumerateWithEntities<ActiveFlag, Skeleton2DRenderer, Transform>())
            {
                if (!row.Item1.Value.Active) continue;
                ref Skeleton2DRenderer c = ref row.Item2.Value;
                if (!Sync(ref c)) continue;
                var s = c.Instance!;
                Matrix4x4 model = Transform.GetWorldMatrix(world, row.Item3.Value);
                Vector3 at = model.Translation;
                if (c.Placed && at != c.LastPosition && Matrix4x4.Invert(model, out var inverse))
                {
                    // The move in the character's own units (its plane, its turn and size).
                    Vector3 local = Vector3.TransformNormal(at - c.LastPosition, inverse) * c.PixelsPerUnit;
                    s.PhysicsMove(local.X, local.Y);
                }
                c.LastPosition = at; c.Placed = true;
                s.PhysicsMode = PhysicsMode.Run;
                s.Update(deltaTime * c.Speed);
            }
        }

        /// <summary>
        /// Makes the character when its file is read (or was replaced) and applies the component's skin and animation.
        /// False while there is nothing to show.
        /// </summary>
        internal static bool Sync(ref Skeleton2DRenderer c)
        {
            if (SkeletonLibrary.Find(c.Skeleton, out var data) != SpriteLibrary.Answer.Ready)
            {
                c.Instance = null; c.ShownData = null;
                return false;
            }
            if (c.Instance == null || c.ShownData != data)
            {
                c.Instance = new SkeletonInstance(data!) { PhysicsMode = PhysicsMode.Skip };
                c.ShownData = data; c.ShownSkin = null; c.ShownAnimation = null; c.Placed = false;
            }
            var s = c.Instance;
            string skin = c.Skin ?? "";
            if (c.ShownSkin != skin)
            {
                s.SetSkin(skin.Length > 0 ? data!.FindSkin(skin) : null);
                s.SetSlotsToSetupPose();
                c.ShownSkin = skin;
            }
            string anim = c.Animation ?? "";
            if (c.ShownAnimation != anim)
            {
                if (anim.Length > 0 && data!.FindAnimation(anim) is { } a) s.Tracks.Play(0, a, c.Loop);
                else { s.Tracks.ClearAll(); s.SetToSetupPose(); }
                c.ShownAnimation = anim;
                s.Update(0);
            }
            else if (s.Tracks.GetCurrent(0) is { } e) e.Loop = c.Loop;
            s.Color = new Rgba(c.Color.X, c.Color.Y, c.Color.Z, c.Color.W);
            return true;
        }
    }
}
