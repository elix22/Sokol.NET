using System.Numerics;
using GameEditor.Framework.ECS;
using GameEditor.Framework.ECS.Components;
using GameEditor.Framework.Scene;
using Xunit;

namespace Scene.Tests
{
    /// <summary>Effekseer effects on entities (plan M12): the ParticleEffect block, the camera a view's effects are drawn with.</summary>
    public sealed class ParticleEffectTests
    {
        static readonly ECSWorld World = ECSWorld.Instance;

        static GameEditor.Framework.Scene.Scene NewScene() { World.Clear(); return new GameEditor.Framework.Scene.Scene("t"); }

        [Fact]
        public void An_effect_comes_back_from_a_scene_as_it_was_saved()
        {
            var s = NewScene();
            World.AddComponent(s.CreateEntity("Fire"), new ParticleEffect
            {
                Effect = "Effects/Laser01.efkefc", PlayOnStart = false, Loop = false, Speed = 0.5f, Scale = 2f,
                Color = new Vector4(1, 0.5f, 0.25f, 0.75f), Visible = false,
            });
            string saved = SceneSerializer.Serialize(s);
            Assert.Contains("\"ParticleEffect\":{\"File\":\"Effects/Laser01.efkefc\",\"OnStart\":false,\"Loop\":false,\"Speed\":0.5,\"Scale\":2,\"Color\":[1,0.5,0.25,0.75],\"Vis\":false}", saved);
            var loaded = new GameEditor.Framework.Scene.Scene("x");
            SceneSerializer.Deserialize(saved, loaded);
            Assert.Equal(saved, SceneSerializer.Serialize(loaded));
        }

        [Fact]
        public void A_scene_with_no_effect_does_not_mention_one()
        {
            var s = NewScene();
            s.CreateEntity("Plain");
            Assert.DoesNotContain("ParticleEffect", SceneSerializer.Serialize(s));
        }

        // The views give a view-projection only; the camera recovered from it is the one it was made with.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void The_camera_of_a_view_is_found_from_its_view_projection(bool orthographic)
        {
            var eye = new Vector3(3, 4, 10);
            var view = Matrix4x4.CreateLookAt(eye, new Vector3(-1, 1, 0), Vector3.UnitY);
            var proj = orthographic ? Matrix4x4.CreateOrthographic(16, 9, 0.1f, 100f)
                                    : Matrix4x4.CreatePerspectiveFieldOfView(1f, 16f / 9f, 0.1f, 100f);
            var viewProj = view * proj;

            Assert.True(ParticleEffectSystem.Camera(viewProj, out var v, out var p));
            AssertClose(viewProj, v * p);
            // the same turn (what billboards face): the view's rotation rows match
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    Assert.InRange(MathF.Abs(v[r, c] - view[r, c]), 0f, 1e-3f);
            if (!orthographic)
            {
                Matrix4x4.Invert(v, out var inv);
                Assert.InRange(Vector3.Distance(inv.Translation, eye), 0f, 1e-2f);
            }
        }

        static void AssertClose(in Matrix4x4 a, in Matrix4x4 b)
        {
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    Assert.InRange(MathF.Abs(a[r, c] - b[r, c]), 0f, 1e-3f * MathF.Max(1f, MathF.Abs(a[r, c])));
        }
    }
}
