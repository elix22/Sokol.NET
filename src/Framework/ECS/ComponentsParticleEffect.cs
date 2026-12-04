using System.Numerics;

namespace GameEditor.Framework.ECS.Components
{
    /// <summary>
    /// Plays an Effekseer effect (plan M12: an .efkefc made in the Effekseer editor) at its entity: it moves, turns and scales
    /// with the entity, is drawn with the scene (depth-tested against the meshes) and stops when the entity goes. Scene block
    /// "ParticleEffect". A script starts, stops or steers it through <see cref="Scene.ParticleEffectSystem"/> (Play, Stop,
    /// HandleOf: the effect's dynamic inputs and triggers).
    /// </summary>
    public struct ParticleEffect
    {
        /// <summary>The effect's file below Assets: "Effects/Laser01.efkefc".</summary>
        public string Effect;
        /// <summary>Starts when the scene does (else when a script calls Play).</summary>
        public bool PlayOnStart;
        /// <summary>Starts again when it ends.</summary>
        public bool Loop;
        /// <summary>1 plays at the effect's own speed; 0 stands still.</summary>
        public float Speed;
        /// <summary>Multiplies the entity's scale.</summary>
        public float Scale;
        /// <summary>Multiplies the effect's colours: (1, 1, 1, 1) shows them as they are.</summary>
        public Vector4 Color;
        public bool Visible;

        public static ParticleEffect Default => new()
        {
            Effect = "", PlayOnStart = true, Loop = true, Speed = 1f, Scale = 1f, Color = Vector4.One, Visible = true,
        };
    }
}
