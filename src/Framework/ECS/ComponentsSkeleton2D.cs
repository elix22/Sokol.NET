using System.Numerics;

namespace GameEditor.Framework.ECS.Components
{
    /// <summary>
    /// Shows a 2D skeleton made in the GameEditor's Skeleton panel (scene block "Skeleton2D"): its exported game file
    /// (<see cref="Skeleton"/>, a .rigb with its .pages.json and images beside it), in the entity's XY plane, sorted with
    /// the sprites by <see cref="Layer"/>, then <see cref="Order"/>, then distance from the camera. While the game plays it
    /// plays <see cref="Animation"/>; a script changes the animation, speed and skin, or reaches the character through
    /// <see cref="Instance"/> (tracks, constraints, physics). Moving the entity moves its physics bones' lag with it.
    /// </summary>
    /// <summary>How a 2D skeleton turns in a 3D scene: with its entity (Off), square on to the camera (Full), or to the camera while staying upright (Y).</summary>
    public enum Skeleton2DBillboard : byte { Off, Full, Y }

    public struct Skeleton2DRenderer
    {
        /// <summary>100 skeleton units are one world unit, as 100 pixels of a sprite are.</summary>
        public const float DefaultPixelsPerUnit = 100f;

        /// <summary>The game file's key below Assets: "Skeletons/pip.rigb".</summary>
        public string Skeleton;
        /// <summary>The animation played on track 0 while the game plays (none: the setup pose).</summary>
        public string Animation;
        /// <summary>The skin worn (none: the default skin only).</summary>
        public string Skin;
        public bool Loop;
        /// <summary>1 plays at the animation's own speed; 0 stands still.</summary>
        public float Speed;
        /// <summary>Multiplies the character's colours: (1, 1, 1, 1) shows them as they are.</summary>
        public Vector4 Color;
        public int Layer, Order;
        public bool Visible;
        /// <summary>Skeleton units per world unit.</summary>
        public float PixelsPerUnit;
        /// <summary>
        /// In a 3D scene: Off - the entity's XY plane, turned as the entity is; Full - facing the camera square on; Y - facing
        /// the camera while staying upright (a character standing on the ground). The entity's position and scale are kept.
        /// </summary>
        public Skeleton2DBillboard Billboard;

        // ── Set while the scene runs; not saved ──
        /// <summary>The character on screen, made when its file has been read.</summary>
        public Anim2D.SkeletonInstance? Instance;
        internal Anim2D.SkeletonData? ShownData;
        internal string? ShownAnimation, ShownSkin;
        internal Vector3 LastPosition;
        internal bool Placed;

        public static Skeleton2DRenderer Default => new()
        {
            Skeleton = "", Animation = "", Skin = "", Loop = true, Speed = 1f, Color = Vector4.One, Visible = true,
            PixelsPerUnit = DefaultPixelsPerUnit,
        };
    }
}
