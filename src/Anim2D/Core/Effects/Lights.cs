using System;
using System.Numerics;

namespace Anim2D
{
    public sealed partial class DrawList
    {
        /// <summary>The most lights a batch takes (more are left out, the first ones kept).</summary>
        public const int MaxLights = 8;
        readonly WorldLight[] _lights = new WorldLight[MaxLights];
        bool _lit;

        /// <summary>The lights of the skeletons added since <see cref="Clear"/>, in world space (plan M12).</summary>
        public ReadOnlySpan<WorldLight> Lights => _lights.AsSpan(0, LightCount);
        public int LightCount { get; private set; }
        /// <summary>The light lit slots get where no light reaches: the first lit skeleton's.</summary>
        public Rgba Ambient { get; private set; } = Rgba.White;
        bool _ambientSet;

        void ClearLights() { LightCount = 0; _ambientSet = false; Ambient = Rgba.White; }

        /// <summary>A skeleton's lights, placed by their bones as it is now, join the batch's.</summary>
        void GatherLights(SkeletonInstance skeleton)
        {
            var data = skeleton.Data;
            if (!_ambientSet && (data.Lights.Count > 0 || AnyLit(data))) { Ambient = data.Ambient; _ambientSet = true; }
            var lights = data.Lights;
            for (int i = 0; i < lights.Count && LightCount < MaxLights; i++)
            {
                var ld = lights[i];
                var b = skeleton.Bones[ld.Bone.Index];
                if (!b.Active) continue;
                var p = b.LocalToWorld(new Vector2(ld.X, ld.Y));
                float a = b.LocalToWorldRotation(ld.Rotation) * (MathF.PI / 180f);
                float scale = MathF.Sqrt(MathF.Abs(b.A * b.D - b.B * b.C));
                float outer = Math.Clamp(ld.Cone, 0.5f, 180f) * (MathF.PI / 180f);
                float inner = outer * (1f - Math.Clamp(ld.Softness, 0f, 1f));
                _lights[LightCount++] = new WorldLight
                {
                    X = p.X, Y = p.Y, DirX = MathF.Cos(a), DirY = MathF.Sin(a),
                    Radius = MathF.Max(1e-3f, ld.Radius * scale), Height = MathF.Max(0f, ld.Height * scale),
                    Intensity = ld.Intensity, Falloff = MathF.Max(0.01f, ld.Falloff),
                    CosOuter = MathF.Cos(outer), CosInner = MathF.Cos(inner),
                    Color = ld.Color, Spot = ld.Kind == LightKind.Spot,
                };
            }
        }

        static bool AnyLit(SkeletonData data)
        {
            var slots = data.Slots;
            for (int i = 0; i < slots.Count; i++) if (slots[i].Lit) return true;
            return false;
        }

        void AppendLights(DrawList other)
        {
            if (!_ambientSet && other._ambientSet) { Ambient = other.Ambient; _ambientSet = true; }
            for (int i = 0; i < other.LightCount && LightCount < MaxLights; i++) _lights[LightCount++] = other._lights[i];
        }
    }
}
